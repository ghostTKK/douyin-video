# 按原片顺序导出文案

这个工具从已有转写结果中匹配视频，按资源管理器中记录的顺序导出编号 TXT 和对照清单。需要 Node.js 18.17 或更高版本。只有采集窗口顺序时需要 Windows 资源管理器和 .NET Framework 4.x 编译器。

## 双击使用

1. 在资源管理器中打开原片文件夹，排好顺序。双击 `capture.cmd`，根据提示选择窗口并核对前五条。首次运行会编译 `bin/View.exe`。
2. 用映集完成本地视频转写。已经转写过的文件可以直接进入下一步。
3. 双击 `export.cmd`。工具按最新批次进行匹配，在终端中显示对照清单的位置。

默认批次和导出结果分别保存在 `%LOCALAPPDATA%\com.yingji.transcript\order` 下的 `批次_*` 和 `结果_*` 文件夹。每次导出都会新建结果目录，原片、转写记录、旧批次和已导出的文件均保留。

## 从项目根目录运行

```powershell
powershell.exe -NoProfile -File .\tools\transcript-order\build.ps1
npm run order -- capture
npm run order -- export
```

也可以使用 `node .\tools\transcript-order\order.cjs` 代替 `npm run order --`。已有批次可直接导出，无需编译采集器。以下示例读取归档中的一个旧批次，并显式指定转写库和结果目录。

```powershell
npm run order -- export ".\legacy\work\run\批次_20261229081205997" --library ".\local\本地导入" --output ".\local\导出"
```

| 参数 | 用途 |
| --- | --- |
| `--workspace 目录` | 指定批次父目录。记录和导出时使用同一个目录。 |
| `export [批次路径]` | 可传入批次文件夹或顺序文件。省略时读取批次父目录中最新的 `批次_数字\order.json`。 |
| `--output 目录` | 指定新结果的父目录，默认使用批次父目录。 |
| `--library 目录` | 指定直接存放各条转写记录子目录的目录。 |
| `--config 文件` | 使用另一份映集配置。与 `--library` 二选一。 |

省略 `--library` 和 `--config` 时，工具优先使用新版桌面端最近一次成功转写的目录。如果没有可用记录，工具读取 `%LOCALAPPDATA%\com.yingji.transcript\data\config.json` 中的 `output_dir`，并在其下查找 `本地导入`。缺少旧配置或未指定输出目录时，查找 `data\output\本地导入`。相对配置值按该配置文件所在目录解析。

## 匹配规则

- `order.json` 是按顺序排列的原片路径数组，支持 UTF-8 和 UTF-8 BOM。相对原片路径以顺序文件所在目录为基准。旧批次中指向其他电脑的绝对路径无法自动找回，原片位置变化时可复制一份顺序文件并更新路径。
- 转写库内每条记录有独立子目录，包含 `studio.metadata.json` 和 `video.transcript.txt`。元数据的 `sha256` 用于匹配原片内容，`source_path` 用于优先选择原路径相同的记录。
- 如果同一原片有多份不同的候选文案，工具会在清单中标为待核对。缺少文案或原片不可读时同样保留原编号。导出的文案和清单使用带 BOM 的 UTF-8 编码。

运行 `node --test tests/node/order.test.cjs` 可离线验证导出逻辑。
