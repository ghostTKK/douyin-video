[CmdletBinding()]
param(
    [ValidateNotNullOrEmpty()]
    [string] $Source,
    [string] $Destination = $env:YINGJI_DATA_DIR
)

$ErrorActionPreference = 'Stop'
if (!$PSBoundParameters.ContainsKey('Source')) {
    $Source = Join-Path (Split-Path -Parent $PSScriptRoot) 'legacy\work\主页试用记录'
}
if ([string]::IsNullOrWhiteSpace($Destination)) {
    $Destination = Join-Path $env:LOCALAPPDATA 'Yingji\Douyin'
}
$Source = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Source)
$Destination = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Destination)
$oldStage = Join-Path $Source '已提取待保存'
$records = Join-Path $Destination 'records'
$stage = Join-Path $Destination 'stage'
$stats = [ordered]@{ Records = 0; Staged = 0; Reports = 0; Conflicts = 0; Incomplete = 0; Errors = 0 }

function Assert-DataDirectory([string] $Path) {
    # A junction must not redirect an import into unrelated folders.
    for ($dir = [IO.DirectoryInfo]::new($Path); $null -ne $dir; $dir = $dir.Parent) {
        if ((Test-Path -LiteralPath $dir.FullName) -and
            (!$dir.Exists -or ($dir.Attributes -band [IO.FileAttributes]::ReparsePoint))) {
            throw "请使用普通目录，检测到文件或链接 $($dir.FullName)"
        }
    }
}

function Test-StagedPair([IO.Stream] $Video, [IO.Stream] $Title) {
    $header = [byte[]]::new(12)
    if ($Video.Read($header, 0, 12) -ne 12 -or
        [Text.Encoding]::ASCII.GetString($header, 4, 4) -cne 'ftyp') { return $false }
    $Video.Position = 0
    $reader = [IO.StreamReader]::new($Title, [Text.Encoding]::UTF8, $true, 1024, $true)
    try { return ![string]::IsNullOrWhiteSpace($reader.ReadToEnd()) }
    finally { $reader.Dispose(); $Title.Position = 0 }
}

function Copy-LegacyEntry([string] $Kind, [string[]] $Files, [string[]] $Targets) {
    $inputs = @()
    $outputs = @()
    $complete = $false
    try {
        foreach ($target in $Targets) {
            if (Test-Path -LiteralPath $target) { $stats.Conflicts++; return }
        }
        foreach ($file in $Files) {
            if (!(Test-Path -LiteralPath $file -PathType Leaf) -or
                ([IO.File]::GetAttributes($file) -band [IO.FileAttributes]::ReparsePoint)) {
                $stats.Incomplete++
                return
            }
            $inputs += [IO.File]::OpenRead($file)
        }
        if ($Kind -eq 'Staged' -and !(Test-StagedPair $inputs[0] $inputs[1])) {
            $stats.Incomplete++
            return
        }
        # Reserve both filenames before copying. CreateNew never truncates an existing file.
        foreach ($target in $Targets) {
            $outputs += [IO.File]::Open($target, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write, [IO.FileShare]::None)
        }
        for ($i = 0; $i -lt $inputs.Count; $i++) {
            $inputs[$i].CopyTo($outputs[$i])
            $outputs[$i].Flush()
        }
        $complete = $true
        $stats[$Kind]++
    } catch {
        $stats.Errors++
        Write-Warning "导入失败 $($Files[0])。$($_.Exception.Message)"
    } finally {
        foreach ($stream in $inputs) { $stream.Dispose() }
        foreach ($stream in $outputs) {
            $stream.Dispose()
            # Roll back only files that this call successfully created.
            if (!$complete) { [IO.File]::Delete($stream.Name) }
        }
    }
}

if (!(Test-Path -LiteralPath $Source -PathType Container)) { throw "未找到旧记录目录 $Source" }
if ($Source.TrimEnd('\') -eq $Destination.TrimEnd('\')) { throw '源目录和目标目录不能相同。' }
foreach ($path in $Source, $oldStage, $records, $stage) { Assert-DataDirectory $path }
[void][IO.Directory]::CreateDirectory($records)
[void][IO.Directory]::CreateDirectory($stage)

foreach ($file in Get-ChildItem -LiteralPath $Source -File -Force -Filter '*.txt') {
    if ($file.Name -cmatch '^[0-9]{15,22}\.txt$') {
        Copy-LegacyEntry 'Records' $file.FullName (Join-Path $records $file.Name)
    }
}
$report = Join-Path $Source '未保存清单.html'
if (Test-Path -LiteralPath $report) {
    Copy-LegacyEntry 'Reports' $report (Join-Path $Destination 'legacy-report.html')
}
if (Test-Path -LiteralPath $oldStage -PathType Container) {
    $ids = Get-ChildItem -LiteralPath $oldStage -File -Force | ForEach-Object {
        if ($_.Name -cmatch '^([0-9]{15,22})\.mp4(?:\.title)?$') { $Matches[1] }
    } | Sort-Object -Unique
    foreach ($id in $ids) {
        $video = Join-Path $oldStage "$id.mp4"
        $target = Join-Path $stage "$id.mp4"
        Copy-LegacyEntry 'Staged' @($video, "$video.title") @($target, "$target.title")
    }
}

[pscustomobject] $stats
if ($stats.Errors) { throw "有 $($stats.Errors) 项导入失败。请关闭占用文件的程序并检查目录权限后重试。" }
