[CmdletBinding()]
param([switch]$Browser, [switch]$Speech, [ValidateSet('Debug','Release')][string]$Configuration = 'Release')
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Push-Location -LiteralPath $root
try {
    & (Join-Path $PSScriptRoot 'build.ps1') -Configuration $Configuration
    & .\tools\transcript-order\build.ps1
    & .\tests\import-legacy.ps1
    $cases = @(Get-ChildItem -Path .\tests\node -File -Filter '*.test.cjs' | ForEach-Object { $_.FullName })
    & node.exe --test $cases
    if ($LASTEXITCODE -ne 0) { throw 'Node tests failed.' }
    $python = Join-Path $root '.venv\Scripts\python.exe'
    if (!(Test-Path -LiteralPath $python)) { $python = 'python.exe' }
    & $python -B -m unittest discover -s tests/python
    if ($LASTEXITCODE -ne 0) { throw 'Python tests failed.' }

    $directory = Join-Path $root 'artifacts\tests'
    [void][IO.Directory]::CreateDirectory($directory)
    foreach ($file in 'Yingji.Douyin.exe','Yingji.Douyin.exe.config','Microsoft.Web.WebView2.Core.dll','Microsoft.Web.WebView2.WinForms.dll','WebView2Loader.dll') {
        Copy-Item -LiteralPath (Join-Path $root "artifacts\$Configuration\$file") -Destination $directory -Force
    }
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    $exe = Join-Path $directory 'DesktopTests.exe'
    $sources = @(Get-ChildItem -Path .\tests\desktop -Filter '*.cs' -File | ForEach-Object { $_.FullName })
    & $compiler /nologo /codepage:65001 /target:exe "/out:$exe" "/r:$directory\Yingji.Douyin.exe" `
        "/r:$directory\Microsoft.Web.WebView2.Core.dll" "/r:$directory\Microsoft.Web.WebView2.WinForms.dll" `
        /r:System.Web.Extensions.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll $sources
    if ($LASTEXITCODE -ne 0) { throw 'Desktop test compilation failed.' }
    $flags = @()
    if ($Browser) { $flags += '--browser' }
    if ($Speech) {
        & (Join-Path $PSScriptRoot 'speech-fixture.ps1')
        $flags += '--speech'
    }
    & $exe @flags
    if ($LASTEXITCODE -ne 0) { throw 'Desktop tests failed.' }
} finally {
    Pop-Location
}
