# 本地视频转写

这套命令行工具用 faster-whisper 在本机 CPU 上识别口播，计算精度为 INT8。它读取原片，生成文字、字幕和元数据。原片留在原位置，工具不会上传视频。默认只从本地读取模型。

## 安装

在项目根目录打开 Windows PowerShell 5.1 或更高版本。首次配置需要 uv 或 Python 3.10 及以上版本。

```powershell
powershell.exe -NoProfile -File .\scripts\setup-transcription.ps1
```

脚本优先使用 uv，也可以使用 Python 自带的 venv 和 pip。它会在项目的 `.venv` 内安装依赖，并从 Hugging Face 下载 `tiny` 模型到 `local\models\tiny`。再次运行会复用已安装的依赖和能离线加载的模型。脚本会先验证新模型再替换不完整的旧目录，并保留旧目录的备份。

桌面程序会自动发现项目中的 `tiny` 模型。要为桌面程序选用其他模型，可在同一个 PowerShell 窗口中运行以下命令。可将 `small` 改为 `medium` 或 `large-v3`。设置只在当前会话和其启动的程序中生效。

```powershell
powershell.exe -NoProfile -File .\scripts\setup-transcription.ps1 -Model small
$env:YINGJI_MODEL = (Resolve-Path ".\local\models\small").Path
powershell.exe -NoProfile -File .\scripts\start.ps1
```

如果只想安装依赖并使用已有模型，可以手动安装。已有 `.venv` 时跳过第一行。

```powershell
python -m venv .venv
.\.venv\Scripts\python.exe -m pip install -r .\tools\transcribe\requirements.txt
```

## 转写

运行默认安装脚本后，命令行通过 `--model` 指定本地目录即可直接转写。也可以使用 Hugging Face 缓存中的模型名称 `tiny`、`small`、`medium` 或 `large-v3`。省略该参数时，命令行在缓存中查找 `small`。

```powershell
.\.venv\Scripts\python.exe .\tools\transcribe\transcribe.py ".\视频\片段 1.mp4" ".\视频\片段 2.mp4" --output ".\结果" --model ".\local\models\tiny" --prompt "映集、工作服"
```

如果本机尚未缓存模型，有两种准备方式。

- 使用已有的 CTranslate2 模型目录。目录中需要有 `model.bin`、`config.json`、`tokenizer.json` 和模型自带的其他文件。
- 允许本次命令通过 Hugging Face 下载指定模型。仅在命令中显式添加 `--download` 时才允许下载。后续命令可省略此参数，继续使用本地缓存。

```powershell
.\.venv\Scripts\python.exe .\tools\transcribe\transcribe.py ".\视频\片段 1.mp4" --output ".\结果" --model ".\模型\faster-whisper-small"
.\.venv\Scripts\python.exe .\tools\transcribe\transcribe.py ".\视频\片段 1.mp4" --output ".\结果" --model tiny --download
```

## 批量任务与顺序导出

`--manifest` 接受 UTF-8 编码的 JSON 字符串数组，兼容带 BOM 的文件。可以直接使用[顺序导出工具](../transcript-order/README.md)记录的 `order.json`。清单内的相对路径从清单所在目录起算，命令行位置参数从当前工作目录起算。混用时先处理位置参数，再处理清单。

```json
["视频/片段 1.mp4", "视频/片段 2.mp4"]
```

```powershell
.\.venv\Scripts\python.exe .\tools\transcribe\transcribe.py --manifest ".\order.json" --output ".\结果" --model ".\local\models\tiny"
node .\tools\transcript-order\order.cjs export ".\order.json" --library ".\结果\本地导入" --output ".\编号文案"
```

每次成功都会在 `<输出根目录>\本地导入\<原片名>_<唯一编号>\` 中新建四个文件。重跑会保留旧版本及人工修改。如果同一原片已有多份不同文案，顺序导出工具会提示核对。

| 文件 | 内容 |
| --- | --- |
| `video.transcript.txt` | 每个识别片段一行 |
| `video.srt` | 带毫秒时间戳的字幕 |
| `video.transcript.json` | 分段文字、时间、自动检测的语言和识别参数 |
| `studio.metadata.json` | 原片绝对路径、SHA-256、文件名和唯一编号 |

若没有识别到语音，文字与字幕文件为空，JSON 中 `no_transcribed_speech` 为 `true`。识别结果未经人工校对。分享结果前请留意元数据中的本地路径。

## 调用约定与测试

标准输出和标准错误使用 UTF-8。标准输出逐条报告进度和结果目录，标准错误报告失败。单条失败后继续处理其余文件。退出码 `0` 表示全部处理完成，`1` 表示有文件处理失败，`2` 表示清单、参数、模型或启动环境有误。

以下测试使用模拟模型和临时文件，无需联网或下载模型。

```powershell
.\.venv\Scripts\python.exe -B -m unittest discover -s tests/python -v
```
