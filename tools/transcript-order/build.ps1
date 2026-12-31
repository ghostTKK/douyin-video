$ErrorActionPreference = 'Stop'
$compiler = @('Framework64', 'Framework') |
    ForEach-Object { Join-Path $env:WINDIR "Microsoft.NET\$_\v4.0.30319\csc.exe" } |
    Where-Object { Test-Path -LiteralPath $_ -PathType Leaf } |
    Select-Object -First 1
if (-not $compiler) { throw 'Install the .NET Framework 4.x compiler to build View.exe.' }

$bin = Join-Path $PSScriptRoot 'bin'
[void](New-Item -ItemType Directory -Path $bin -Force)
$target = Join-Path $bin 'View.exe'
& $compiler /nologo /codepage:65001 /optimize+ /target:exe /r:Microsoft.CSharp.dll "/out:$target" (Join-Path $PSScriptRoot 'View.cs')
if ($LASTEXITCODE -ne 0) { throw "View.exe build failed ($LASTEXITCODE)." }
Write-Output "Built $target"
