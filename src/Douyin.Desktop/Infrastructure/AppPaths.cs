using System;
using System.IO;
using System.Text.RegularExpressions;

namespace Yingji
{
    internal sealed class AppPaths
    {
        public readonly string Root, Project, Browser, Report, Node, Python, Transcriber;
        public string Model { get; private set; }
        public string Prompt { get; private set; }
        public string Folder { get; private set; }

        public AppPaths(string data = null)
        {
            Root = Path.GetFullPath(data ?? Setting("YINGJI_DATA_DIR", Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Yingji", "Douyin")));
            Directory.CreateDirectory(Root);
            Project = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", ".."));
            Browser = Path.Combine(Root, "browser");
            Report = Path.Combine(Root, "未保存清单.html");
            Node = Setting("YINGJI_NODE", "node.exe");
            Python = Setting("YINGJI_PYTHON", Path.Combine(Project, ".venv", "Scripts", "python.exe"));
            Transcriber = Path.Combine(Project, "tools", "transcribe", "transcribe.py");
            var choice = Path.Combine(Root, "model.txt");
            var vocabulary = Path.Combine(Root, "prompt.txt");
            string configured = Setting("YINGJI_MODEL", File.Exists(choice) ? File.ReadAllText(choice).Trim() : "tiny");
            try { Model = ResolveModel(configured); }
            catch (ArgumentException) { Model = ResolveModel("tiny"); }
            Prompt = File.Exists(vocabulary) ? File.ReadAllText(vocabulary).Trim() : "";
            Folder = Environment.GetFolderPath(Environment.SpecialFolder.MyVideos);
            if (String.IsNullOrEmpty(Folder)) Folder = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            string preference = Path.Combine(Root, "output.txt");
            if (File.Exists(preference))
            {
                var last = File.ReadAllText(preference).Trim();
                // A removable drive or network share may be unavailable at startup.
                // Keep the user's destination visible and check it only when used.
                if (last.Length != 0) Folder = last;
            }
        }

        private string ResolveModel(string name)
        {
            if (name == "tiny" || name == "small" || name == "medium" || name == "large-v3")
            {
                var local = Path.Combine(Project, "local", "models", name);
                return File.Exists(Path.Combine(local, "model.bin")) ? local : name;
            }
            if (!Directory.Exists(name) || !Path.IsPathRooted(name))
                throw new ArgumentException("请选择模型名称或填写已安装模型的完整目录。");
            return Path.GetFullPath(name);
        }

        public void SetTranscription(string model, string prompt)
        {
            if (String.IsNullOrWhiteSpace(model)) throw new ArgumentException("请选择语音模型。");
            if (prompt.IndexOfAny(new[] { '"', '\n', '\r' }) >= 0)
                throw new ArgumentException("请用逗号分隔专业词汇，避免双引号和换行。");
            string resolved = ResolveModel(model);
            File.WriteAllText(Path.Combine(Root, "model.txt"), model);
            File.WriteAllText(Path.Combine(Root, "prompt.txt"), prompt);
            Model = resolved;
            Prompt = prompt;
        }

        private static string Setting(string name, string fallback)
        {
            string value = Environment.GetEnvironmentVariable(name);
            return String.IsNullOrWhiteSpace(value) ? fallback : Environment.ExpandEnvironmentVariables(value);
        }

        public string NormalizeFolder(string directory)
        {
            string value = (directory ?? "").Trim().Replace('/', '\\');
            if (value.Length >= 2 && value[0] == '"' && value[value.Length - 1] == '"')
                value = value.Substring(1, value.Length - 2).Trim();
            if (value.Length == 0) throw new ArgumentException("请输入保存位置或选择文件夹。");

            // IsPathRooted also accepts drive-relative and root-relative paths.
            bool unc = value.StartsWith(@"\\", StringComparison.Ordinal);
            if (!Regex.IsMatch(value, @"\A(?:[a-zA-Z]:\\|\\\\[^\\]+\\[^\\]+(?:\\|\z))") ||
                value.StartsWith(@"\\.\", StringComparison.Ordinal))
                throw new ArgumentException("请输入完整路径，例如 D:\\视频 或 \\\\服务器\\共享目录。");

            string[] parts = value.Substring(unc ? 2 : 3).Split('\\');
            for (int i = 0; i < parts.Length; i++)
            {
                string part = parts[i];
                if ((part == "." || part == "..") && (!unc || i > 1)) continue;
                if (part.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
                    part.EndsWith(".") || part.EndsWith(" ") ||
                    Regex.IsMatch(part, @"\A(?:CON|PRN|AUX|NUL|CONIN\$|CONOUT\$|(?:COM|LPT)[0-9¹²³]) *(?:\.|$)",
                        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
                    throw new ArgumentException("保存位置包含 Windows 不支持的文件夹名称。");
            }

            string full = Path.GetFullPath(value);
            if (full.Length > Path.GetPathRoot(full).Length) full = full.TrimEnd('\\');
            if (full.Length > 230) throw new PathTooLongException("保存路径过长，请使用不超过 230 个字符的目录。");
            if ((full + "\\").StartsWith(Path.Combine(Root, "stage") + "\\", StringComparison.OrdinalIgnoreCase))
                throw new IOException("保存目录不能位于临时区内。");
            if (File.Exists(full)) throw new IOException("保存位置指向文件，请选择文件夹。");
            return full;
        }

        public void SetFolder(string directory)
        {
            string full = NormalizeFolder(directory);
            Directory.CreateDirectory(full);
            string preference = Path.Combine(Root, "output.txt");
            if (Folder == full && File.Exists(preference)) return;
            string temp = Path.Combine(Root, Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                File.WriteAllText(temp, full);
                if (File.Exists(preference)) File.Replace(temp, preference, null);
                else File.Move(temp, preference);
                Folder = full;
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }
    }
}
