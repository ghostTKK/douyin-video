# WebView2 本地依赖

本目录保留原工作区已有的三个 Microsoft WebView2 文件，文件版本均为 1.0.2365.46。主程序按 x64 构建，启动时从程序目录加载组件。WebView2 浏览器运行时需要另行安装在系统中。

| 文件 | SHA-256 |
| --- | --- |
| Microsoft.Web.WebView2.Core.dll | `98FE2F435D4A3AAAC4B96F4EF11915F12AAAC5BA702214ECA2154F575E3D9D10` |
| Microsoft.Web.WebView2.WinForms.dll | `449579558F62144F0E884324BDE96CA188C6FF2FBDBDC5AFF5B82BE0850D79F9` |
| WebView2Loader.dll | `95A001A77B41C642B63D2D5A583CD868C9782C806F9CC03FF55EE95E46601A23` |

升级时请成套替换，并运行 `npm.cmd test -- -Browser` 验证编译、初始化和脚本注入。
