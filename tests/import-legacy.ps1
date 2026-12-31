$ErrorActionPreference = 'Stop'
$scriptFile = Join-Path (Split-Path -Parent $PSScriptRoot) 'scripts\import-legacy.ps1'
$temp = [IO.Path]::GetFullPath([IO.Path]::GetTempPath())
$name = 'yingji-import-' + [Guid]::NewGuid().ToString('N')
$root = Join-Path $temp $name
$previousData = $env:YINGJI_DATA_DIR
$previousLocal = $env:LOCALAPPDATA

function Assert-Import([bool] $Condition, [string] $Message) {
    if (!$Condition) { throw $Message }
}

function Set-FixtureText([string] $Path, [string] $Text) {
    [IO.File]::WriteAllText($Path, $Text, [Text.Encoding]::UTF8)
}

try {
    # Run a copy inside a synthetic repo, even when exercising all default arguments.
    $scripts = Join-Path $root 'scripts'
    $legacy = Join-Path $root 'legacy\work\主页试用记录'
    $oldStage = Join-Path $legacy '已提取待保存'
    $data = Join-Path $root '新数据 [测试]'
    $stage = Join-Path $data 'stage'
    $records = Join-Path $data 'records'
    $browser = Join-Path $root 'legacy\work\主页测试浏览器'
    foreach ($dir in $scripts, $oldStage, $stage, $records, $browser) {
        [void][IO.Directory]::CreateDirectory($dir)
    }
    $import = Join-Path $scripts 'import-legacy.ps1'
    [IO.File]::Copy($scriptFile, $import)
    $env:YINGJI_DATA_DIR = $data
    $env:LOCALAPPDATA = Join-Path $root 'Local'

    $good = '7400000000000000001'
    $bad = '7400000000000000002'
    $orphan = '7400000000000000003'
    $blank = '7400000000000000004'
    $titleOnly = '7400000000000000005'
    $conflict = '7400000000000000006'
    $otherConflict = '7400000000000000007'
    $bytes = [byte[]](0, 0, 0, 12, 102, 116, 121, 112, 105, 115, 111, 109)
    foreach ($id in $good, $blank, $orphan, $conflict, $otherConflict) {
        [IO.File]::WriteAllBytes((Join-Path $oldStage "$id.mp4"), $bytes)
    }
    foreach ($id in $good, $bad, $titleOnly, $conflict, $otherConflict) {
        Set-FixtureText (Join-Path $oldStage "$id.mp4.title") '原始标题'
    }
    Set-FixtureText (Join-Path $oldStage "$blank.mp4.title") '   '
    Set-FixtureText (Join-Path $oldStage "$bad.mp4") 'not a valid video'
    Set-FixtureText (Join-Path $oldStage "$good.mp4.part") 'unfinished'
    Set-FixtureText (Join-Path $legacy "$good.txt") '视频路径'
    Set-FixtureText (Join-Path $legacy "$conflict.txt") '历史路径'
    Set-FixtureText (Join-Path $legacy '未保存清单.html') '<html>旧清单</html>'
    Set-FixtureText (Join-Path $legacy '123.txt') 'unrelated'
    Set-FixtureText (Join-Path $browser "$bad.txt") 'unrelated'
    Set-FixtureText (Join-Path $records "$conflict.txt") '已有记录'
    Set-FixtureText (Join-Path $stage "$conflict.mp4.title") '已有标题'
    Set-FixtureText (Join-Path $stage "$otherConflict.mp4") '已有视频'

    $first = & $import
    Assert-Import ($first.Records -eq 1 -and $first.Staged -eq 1 -and $first.Reports -eq 1) 'Missing imports.'
    Assert-Import ($first.Conflicts -eq 3 -and $first.Incomplete -eq 4 -and !$first.Errors) 'Incorrect skip counts.'
    Assert-Import (@(Get-ChildItem -LiteralPath $data -File -Recurse).Count -eq 7) 'Unexpected additional files.'
    Assert-Import ([IO.File]::ReadAllText((Join-Path $stage "$good.mp4.title")) -eq '原始标题') 'Title missing.'
    Assert-Import ([IO.File]::ReadAllText((Join-Path $records "$good.txt")) -eq '视频路径') 'Record missing.'
    Assert-Import ([IO.File]::ReadAllText((Join-Path $data 'legacy-report.html')) -eq '<html>旧清单</html>') 'Report missing.'
    $copied = [IO.File]::ReadAllBytes((Join-Path $stage "$good.mp4"))
    Assert-Import ([Convert]::ToBase64String($bytes) -eq [Convert]::ToBase64String($copied)) 'Video mismatch.'
    Assert-Import ([IO.File]::ReadAllText((Join-Path $records "$conflict.txt")) -eq '已有记录') 'Record overwritten.'
    Assert-Import ([IO.File]::ReadAllText((Join-Path $stage "$conflict.mp4.title")) -eq '已有标题') 'Title overwritten.'
    Assert-Import ([IO.File]::ReadAllText((Join-Path $stage "$otherConflict.mp4")) -eq '已有视频') 'Video overwritten.'

    Set-FixtureText (Join-Path $data 'legacy-report.html') '新清单'
    $again = & $import -Source $legacy -Destination $data
    Assert-Import ($again.Conflicts -eq 6 -and !$again.Records -and !$again.Staged -and !$again.Reports) 'Rerun changed data.'
    Assert-Import ([IO.File]::ReadAllText((Join-Path $data 'legacy-report.html')) -eq '新清单') 'Report overwritten.'
    $env:YINGJI_DATA_DIR = $null
    $local = & $import
    Assert-Import ($local.Staged -eq 3 -and (Test-Path -LiteralPath (Join-Path $env:LOCALAPPDATA 'Yingji\Douyin\legacy-report.html'))) 'Local fallback failed.'

    $rejected = $false
    try { & $import -Source (Join-Path $root 'missing') -Destination $data } catch { $rejected = $true }
    Assert-Import $rejected 'Missing source should fail.'
    $rejected = $false
    try { & $import -Source $legacy -Destination $legacy } catch { $rejected = $true }
    Assert-Import $rejected 'Identical source and destination should fail.'

    $blocked = Join-Path $root 'locked-test'
    $lock = [IO.File]::Open((Join-Path $oldStage "$good.mp4.title"), 'Open', 'Read', 'None')
    $failed = $false
    try {
        & $import -Source $legacy -Destination $blocked -WarningAction SilentlyContinue | Out-Null
    } catch { $failed = $true }
    finally { $lock.Dispose() }
    Assert-Import $failed 'Locked input must surface an error.'
    Assert-Import (!(Test-Path -LiteralPath (Join-Path $blocked "stage\$good.mp4"))) 'Half of a blocked pair imported.'
    Assert-Import (Test-Path -LiteralPath (Join-Path $blocked "records\$good.txt")) 'Unrelated imports did not complete.'
    Write-Output 'PASS legacy import'
} finally {
    $env:YINGJI_DATA_DIR = $previousData
    $env:LOCALAPPDATA = $previousLocal
    if (Test-Path -LiteralPath $root) {
        $resolved = (Resolve-Path -LiteralPath $root).ProviderPath
        if ($resolved -ne [IO.Path]::GetFullPath((Join-Path $temp $name)) -or
            $name -notmatch '^yingji-import-[0-9a-f]{32}$') { throw 'Unexpected test cleanup path.' }
        Remove-Item -LiteralPath $resolved -Recurse -Force
    }
}
