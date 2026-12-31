# 开发说明

## 入口与模块

- [Program.cs](../src/Douyin.Desktop/Program.cs) 启动 WinForms，限制同一个 Windows 会话内的重复启动。
- [UI](../src/Douyin.Desktop/UI/) 中的 MainWindow 按布局、标题栏、通用控件、空列表提示、任务、转写设置和浏览器事件拆分。Symbols 绘制矢量图标，WorkList 绘制作品列表。启动 WebView2 失败时仍可使用本地转写和暂存区。
- [FramedForm](../src/Douyin.Desktop/UI/FramedForm.cs) 在主窗口和转写设置窗口上方放置可穿透的透明图层。[WindowFrame](../src/Douyin.Desktop/UI/WindowFrame.cs) 根据同一条曲线计算窗口可见区域、抗锯齿边缘和两层阴影。移动时只更新图层位置，最大化和最小化时隐藏图层。
- [Core](../src/Douyin.Desktop/Core/) 包含网页数据模型、作品状态、链接识别、JS 参数序列化和 HTML 清单。作品编号始终使用字符串，避免长编号在 JavaScript 中丢失精度。
- [Infrastructure](../src/Douyin.Desktop/Infrastructure/) 中的 AppPaths 管理路径和用户设置，VideoStore 管理暂存、文件名、导出、历史记录和重试，Workers 管理子进程、取消、超时及 UTF-8 输入输出。
- [scan.js](../src/Douyin.Desktop/Scripts/scan.js) 是接收 JSON 对象的函数表达式。scroll 模式返回当前主页的可见作品，caption 模式核对详情页。它不会点击网页按钮。
- [public-video.cjs](../src/Douyin.Desktop/Scripts/public-video.cjs) 解析公开分享页中的数据，检查作者、作品、配乐和地址，再将响应写入临时目录。两个脚本通过项目文件嵌入程序。修改后重新构建即可，无需修改 EXE 中的资源偏移。
- [transcribe.py](../tools/transcribe/transcribe.py) 在 CPU 上运行独立的本地识别流程。桌面程序用 UTF-8 JSON 路径清单传递文件，避免长命令行和特殊文件名问题。

## 任务行为

| 条件 | 行为 |
| --- | --- |
| 主页扫描 | 最多 160 轮，连续 5 轮没有新增条目后结束，轮次间隔 1.2 秒 |
| 可恢复的网络错误、HTTP 408、500、502、503、504 | 单次请求最多尝试 3 次，逐步增加等待间隔 |
| HTTP 401、403 | 标记当前作品失败，不自动重试 |
| HTTP 429 | 当前作品记录失败，桌面批次暂停，其余作品保留待提取状态 |
| 资源限制 | 分享页最多 4 MiB，自动提取的视频最多 512 MiB，Node 单条总时限约 120 秒，桌面端 135 秒后终止超时进程 |
| 保存失败 | 保留暂存对，重试时检查同目录的既有文件及内容 |
| 取消 | 结束当前 Node 或 Python 子进程。导出时会等当前文件完成，避免留下未完成的目标文件 |
| 转写失败 | 已导出的视频仍保留，后续可用「转写本地视频」重新处理 |

导出用临时文件写入目标目录，逐块核对后改名。只有视频和记录都写入成功才移除暂存。旧版保存路径记录仅用于定位候选文件，复用前仍要验证内容。

## 构建与测试

使用 `scripts/build.ps1 -Configuration Debug` 编译调试版本。系统 MSBuild 使用已安装的 Framework 程序集。普通构建不需要下载 NuGet 依赖。桌面程序通过相对路径找到项目内的 Python 脚本和虚拟环境，需要转写时请保留仓库结构。

自动化入口是 [scripts/test.ps1](../scripts/test.ps1)。C# 测试引用实际构建的桌面程序，并在独立临时目录操作。默认不需要真实网络或语音模型。可分别指定 `-Browser` 或 `-Speech`。当网页 DOM 变动时，先更新模拟卡片测试，再改扫描脚本。不要把包含真实登录状态的网页、浏览器资料或生产视频加入测试目录。
