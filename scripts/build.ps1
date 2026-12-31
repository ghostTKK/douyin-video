[CmdletBinding()]
param([ValidateSet('Debug','Release')][string] $Configuration = 'Release')
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$engine = Join-Path $framework 'MSBuild.exe'
$project = Join-Path $root 'src\Douyin.Desktop\Douyin.Desktop.csproj'
$release = (Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full').Release
if ($release -lt 528040 -or !(Test-Path -LiteralPath $engine)) { throw 'Windows x64 with .NET Framework 4.8 is required.' }

# Use the installed Framework reference assemblies on PCs without Visual Studio.
& $engine $project /nologo /verbosity:minimal /t:Build "/p:Configuration=$Configuration" `
    "/p:_TargetFrameworkDirectories=$framework" "/p:_FullFrameworkReferenceAssemblyPaths=$framework"
if ($LASTEXITCODE -ne 0) { throw "MSBuild failed ($LASTEXITCODE)." }
$directory = Join-Path $root "artifacts\$Configuration"
foreach ($file in 'Yingji.Douyin.exe','Microsoft.Web.WebView2.Core.dll','Microsoft.Web.WebView2.WinForms.dll','WebView2Loader.dll') {
    if (!(Test-Path -LiteralPath (Join-Path $directory $file))) { throw "Missing build output $file" }
}
