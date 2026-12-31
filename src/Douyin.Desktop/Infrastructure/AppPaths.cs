using System;
using System.IO;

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
                if (Path.IsPathRooted(last) && Directory.Exists(last)) Folder = last;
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

        public void SetFolder(string directory)
        {
            Folder = Path.GetFullPath(directory);
            File.WriteAllText(Path.Combine(Root, "output.txt"), Folder);
        }
    }
}
