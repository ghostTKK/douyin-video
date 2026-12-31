#Requires -Version 5.1
[CmdletBinding()]
param([ValidateSet('tiny', 'small', 'medium', 'large-v3')][string] $Model = 'tiny')

$ErrorActionPreference = 'Stop'
$Model = $Model.ToLowerInvariant()
$root = Split-Path -Parent $PSScriptRoot
$venv = Join-Path $root '.venv'
$python = Join-Path $venv 'Scripts\python.exe'
$tool = Join-Path $root 'tools\transcribe'
$requirements = Join-Path $tool 'requirements.txt'
$models = Join-Path $root 'local\models'
$target = Join-Path $models $Model
$uv = Get-Command 'uv.exe' -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1

if (!(Test-Path -LiteralPath $python -PathType Leaf)) {
    Write-Host '正在创建项目专用的 Python 虚拟环境。'
    if ($uv) {
        & $uv.Source venv --python '>=3.10' $venv
    } else {
        $system = Get-Command 'python.exe' -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
        if (!$system) { throw '请先安装 uv 或 Python 3.10 及以上版本。' }
        & $system.Source -m venv $venv
    }
    if ($LASTEXITCODE -ne 0) { throw '创建 .venv 失败，请检查本机 Python 版本。' }
}

# Check both the interpreter location and the pinned dependency before installing.
$check = @'
import os, sys
from pathlib import Path
if sys.version_info < (3, 10) or sys.prefix == sys.base_prefix or not os.path.samefile(sys.prefix, sys.argv[1]):
    sys.exit('Expected the project virtual environment with Python >= 3.10')
try:
    import faster_whisper
    pinned = Path(sys.argv[2]).read_text(encoding='utf-8-sig').strip()
    print('ready' if pinned == 'faster-whisper==' + faster_whisper.__version__ else 'install')
except (ImportError, OSError):
    print('install')
'@
$dependency = & $python -B -c $check $venv $requirements
if ($LASTEXITCODE -ne 0) { throw '项目 .venv 不可用，请检查虚拟环境及 Python 版本。' }
if ($dependency -eq 'ready') {
    Write-Host '转写依赖已安装，复用项目 .venv。'
} else {
    Write-Host '正在下载并安装转写依赖到项目 .venv。'
    if ($uv) {
        & $uv.Source pip install --python $python -r $requirements
    } else {
        & $python -m ensurepip
        if ($LASTEXITCODE -ne 0) { throw '无法在虚拟环境中准备 pip。' }
        & $python -m pip install -r $requirements
    }
    if ($LASTEXITCODE -ne 0) { throw '安装转写依赖失败，请检查网络连接和可用磁盘空间。' }
}

# Verify complete models offline. Missing tokenizer files must never trigger a remote fallback.
$verify = @'
import sys
sys.path.insert(0, sys.argv[1])
from transcribe import load_model, SetupError
try:
    load_model(sys.argv[2], False)
except SetupError:
    sys.exit(1)
'@
$complete = $false
if (Test-Path -LiteralPath $target -PathType Container) {
    & $python -B -c $verify $tool $target
    $complete = $LASTEXITCODE -eq 0
}
if ($complete) {
    Write-Host "已离线验证本地 $Model 模型，无需下载。"
} else {
    [void][System.IO.Directory]::CreateDirectory($models)
    $download = Join-Path $models ".$Model.download"
    $parent = (Resolve-Path -LiteralPath $models).Path
    foreach ($item in @($download, $target)) {
        if ((Split-Path -Parent ([System.IO.Path]::GetFullPath($item))) -ne $parent) {
            throw '模型路径超出项目模型目录。'
        }
        if ((Test-Path -LiteralPath $item) -and ((Get-Item -LiteralPath $item -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw '模型路径包含链接，请检查模型目录。'
        }
    }
    Write-Host "正在从 Hugging Face 下载 faster-whisper 的 $Model 模型到 $download 。"
    $fetch = @'
import sys
from faster_whisper.utils import download_model
download_model(sys.argv[1], output_dir=sys.argv[2])
'@
    & $python -B -c $fetch $Model $download
    if ($LASTEXITCODE -ne 0) { throw '模型下载失败，请检查网络后重试。' }
    & $python -B -c $verify $tool $download
    if ($LASTEXITCODE -ne 0) { throw '下载的模型无法离线加载，请检查模型文件和可用内存。' }
    $backup = $null
    if (Test-Path -LiteralPath $target) {
        $backup = "$Model.backup-$([Guid]::NewGuid().ToString('N'))"
        Rename-Item -LiteralPath $target -NewName $backup
        Write-Host "旧模型已保留在 $models\$backup"
    }
    try {
        Rename-Item -LiteralPath $download -NewName $Model
    } catch {
        if ($backup -and !(Test-Path -LiteralPath $target)) {
            Rename-Item -LiteralPath (Join-Path $models $backup) -NewName $Model
        }
        throw
    }
}
Write-Host "转写模型已就绪  $target"
if ($Model -ne 'tiny') {
    Write-Host '在启动桌面程序的 PowerShell 窗口中设置模型路径，可运行以下命令。'
    Write-Host ('$env:YINGJI_MODEL = (Resolve-Path ".\local\models\' + $Model + '").Path')
}
