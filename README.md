# 映集 · 主页视频提取与本地转写

Windows 桌面工具，可扫描抖音账号主页上的可见作品，勾选后暂存和导出 MP4。可以单独转写本地视频，也可以在保存视频后自动生成口播文字和 SRT 字幕。

## 开始使用

双击项目根目录的 **[启动映集.cmd](启动映集.cmd)**。启动脚本会先增量构建，再打开桌面程序。已构建的程序位于 `artifacts\Release\Yingji.Douyin.exe`，使用时保留同目录的 DLL 和配置文件。

- 桌面端需要 Windows x64、.NET Framework 4.8 和 Microsoft Edge WebView2 运行时。工程自带 WebView2 的三个编译和加载依赖，构建不需要 Office 或 Visual Studio。
- 批量提取和顺序导出需要 PATH 中的 Node.js 18.17 或更新版本。本项目的 JS 仅使用内置模块，无需执行 `npm install`。
- 本地转写是可选项。首次配置时使用 uv 或 Python 3.10 及以上版本，在项目根目录运行以下命令。脚本将依赖和模型保存在项目内。

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\setup-transcription.ps1
```

### 从主页保存视频

1. 粘贴 HTTPS 主页链接或分享短链，打开主页。需要登录或验证时，在右侧网页自行完成。
2. 确认当前账号和作品页签，点击「扫描作品」。扫描依据网页已经加载的作品卡片。遇到页面变化、加载较慢或翻页限制，可能无法覆盖全部作品。日期前的 ≈ 表示估算值。
3. 核对勾选范围，点击「提取选中」。中止后，已成功提取的文件会保留。重启后可以用「查看临时区」继续。
4. 如需同步转写，勾选「保存后自动转写」。点击「保存到…」选择目录。程序保留原始标题，替换 Windows 不允许的文件名字符。文件内容相同会复用，重名且内容不同会增加序号。
5. 失败行可以悬停查看原因，点击「未保存清单」导出带原序号、错误信息和原作品链接的 HTML。重新勾选失败项可以重试。若网页本身提供下载功能，可以双击对应作品，在标题及作者核对完成后使用。

请只保存有权下载的作品。遇到服务器拒绝、作者无法核实、禁止下载或独立配乐待确认时，程序会提示原因。HTTP 429 会停止当前批次，尚未处理的作品仍可勾选。重新扫描会重建作品列表，已暂存的文件仍会保留。

### 从本地视频提取文案

点击「转写本地视频」，选择原片和输出目录。默认使用本地 tiny 模型。可在「转写设置」中选择已准备的模型或输入模型目录，也可以填入人名、品牌名等专业词汇。自动识别可能出现同音字等错误，发布前请校对。

转写文件写在所选目录的 `本地导入\原片名_唯一编号\` 中。每次任务新建目录，保留历史结果和原片。识别对象是音频中的说话内容。无可识别语音时，TXT 与 SRT 可能为空。

- [本地转写和模型安装说明](tools/transcribe/README.md)
- [按资源管理器顺序导出编号 TXT](tools/transcript-order/README.md)

## 开发与验证

在项目根目录运行以下命令。PowerShell 禁用 npm 的脚本入口时可以使用 `npm.cmd`。

| 命令 | 用途 |
| --- | --- |
| `npm.cmd run build` | 调用系统 MSBuild，输出 Release 程序 |
| `npm.cmd start` | 构建并启动图形界面 |
| `npm.cmd run test:node` | 测试主页解析、视频提取和文案顺序 |
| `npm.cmd test` | 编译，运行 C#、Node、Python 和旧数据导入测试。Python 测试使用模拟模型，只需 Python 3.10+ |
| `npm.cmd test -- -Browser -Speech` | 额外运行真实 WebView2、桌面控件、系统合成语音和本地模型测试。先完成转写配置 |
| `npm.cmd run order -- --help` | 显示顺序导出参数 |

浏览器集成测试在本机拦截并提供模拟页面，下载测试使用模拟响应。不会从真实账号下载视频。测试截图保存在 `artifacts\window-*.png`。本地模型测试会在 `artifacts\transcribe-smoke` 生成合成语音样片。测试结果不能代表实时网站的可下载比例。

## 工程布局

| 路径 | 职责 |
| --- | --- |
| [Douyin.sln](Douyin.sln) | 可在带 .NET Framework 4.8 开发组件的 Visual Studio 中打开 |
| [src/Douyin.Desktop](src/Douyin.Desktop/) | 主程序、业务状态、浏览器和本地文件处理 |
| [scripts](scripts/) | 构建、启动、测试、安装转写和导入旧记录 |
| [tools](tools/) | 独立本地转写、编号文案导出工具 |
| [tests](tests/) | 合成数据和离线回归测试 |
| [vendor/webview2](vendor/webview2/) | WebView2 托管组件及 x64 加载器 |
| `artifacts/` | 本机生成的程序和测试结果 |
| `local/`、`.venv/` | 仅本机使用的模型、下载缓存和 Python 环境 |
| `legacy/` | 原始目录和压缩包，仅在原工作区保留，构建不依赖此目录 |

更多细节见[开发说明](docs/development.md)和[数据目录与旧版迁移](docs/migration.md)。
