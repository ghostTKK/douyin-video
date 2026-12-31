# 数据目录与旧版迁移

新版将程序文件与运行数据分开。默认数据目录为 `%LOCALAPPDATA%\Yingji\Douyin`，初始保存位置是当前 Windows 用户的视频文件夹。导出或转写时可重新选择。

| 新目录中的项目 | 内容 |
| --- | --- |
| `browser\` | WebView2 独立用户数据，首次打开可能需要重新登录 |
| `stage\` | 每条已提取作品包含同编号的 MP4 和 .mp4.title |
| `records\` | 每个作品编号对应一份成功保存路径记录 |
| `未保存清单.html` | 最近一次处理结果中的失败项和原作品链接 |
| `legacy-report.html` | 导入的旧清单，新版尚未生成清单时可在首页打开 |
| `output.txt`、`library.txt` | 最近选择的输出目录、最近成功转写的文案库 |
| `model.txt`、`prompt.txt` | 语音模型选项和专业词汇 |

## 原工作区

整理前的文件和子目录均保留在 `legacy\work\`，原压缩包为 `legacy\work.zip`。这些文件包含历史脚本、多个 EXE 版本、真实批次记录、网页和浏览器资料。请勿直接共享整个目录或上传原压缩包。部分旧脚本会修改原安装目录或移动数据，新版构建和测试不调用它们。

历史转写程序在 `legacy\work\yingji.exe`。旧目录没有完整的原生转写后端源代码，新版使用独立 Python 实现。旧版软件的资料库、回收站和浏览器登录状态不会自动迁移。旧批次仍可由[顺序导出工具](../tools/transcript-order/README.md)读取。

## 从旧目录导入

关闭桌面程序后，在根目录执行以下命令。

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\import-legacy.ps1
```

默认读取 `legacy\work\主页试用记录`。脚本按作品编号复制历史保存记录、成对的视频及标题文件，以及历史清单。既有目标文件不会被替换，缺失、冲突和错误分别计数。导入不会复制浏览器目录、下载视频或修改原文件。原机路径如果已经失效，历史记录无法恢复对应视频。

可用 `-Source` 指定其他旧记录目录，用 `-Destination` 指定新的数据根目录。源和目标应采用不同的普通目录。

## 运行环境变量

| 变量 | 作用 |
| --- | --- |
| `YINGJI_DATA_DIR` | 指定用户数据根目录，建议使用绝对路径。迁移脚本与顺序导出工具同样支持 |
| `YINGJI_NODE` | 指定 Node.js 可执行文件，默认从 PATH 查找 node.exe |
| `YINGJI_PYTHON` | 指定已安装转写依赖的 Python，默认使用项目的 .venv |
| `YINGJI_MODEL` | 启动时覆盖模型设置，可以填本地模型名或完整目录 |

模型、程序输出、个人数据、浏览器资料和旧版归档不参与 Git 版本管理。迁移至另一台电脑时，请按需单独备份数据和使用中的原片。
