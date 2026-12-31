using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace Yingji
{
    internal sealed class Workers
    {
        private readonly AppPaths paths;
        private readonly VideoStore store;

        public Workers(AppPaths paths, VideoStore store)
        {
            this.paths = paths;
            this.store = store;
        }

        private static string Quote(string value)
        {
            if (value.IndexOfAny(new[] { '"', '\r', '\n', '\0' }) >= 0)
                throw new ArgumentException("参数包含无效字符。");
            int trailing = value.Length - value.TrimEnd('\\').Length;
            return "\"" + value + new string('\\', trailing) + "\"";
        }

        // Redirect both streams before writing stdin. Keep UI cancellation responsive
        // even while the network worker or a local model is blocked.
        private static void Run(string program, string[] args, string input,
            TimeSpan timeout, CancellationToken token, IProgress<string> progress = null)
        {
            token.ThrowIfCancellationRequested();
            var info = new ProcessStartInfo(program, String.Join(" ", args.Select(Quote)))
            {
                UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardInput = input != null,
                RedirectStandardError = true, RedirectStandardOutput = true,
                StandardErrorEncoding = Encoding.UTF8, StandardOutputEncoding = Encoding.UTF8
            };
            using (var process = new Process { StartInfo = info })
            {
                string lastError = "";
                process.ErrorDataReceived += (s, e) => {
                    if (!String.IsNullOrWhiteSpace(e.Data)) lastError = e.Data;
                };
                process.OutputDataReceived += (s, e) => {
                    if (progress != null && !String.IsNullOrEmpty(e.Data)) progress.Report(e.Data);
                };
                try { process.Start(); }
                catch (Win32Exception ex)
                {
                    throw new InvalidOperationException(input != null
                        ? "无法启动 Node.js，请安装 Node.js 18.17 以上版本或配置 YINGJI_NODE。"
                        : "请先运行 scripts\\setup-transcription.ps1 安装本地转写组件。", ex);
                }
                try
                {
                    process.BeginErrorReadLine();
                    process.BeginOutputReadLine();
                    if (input != null)
                    {
                        byte[] bytes = Encoding.UTF8.GetBytes(input);
                        process.StandardInput.BaseStream.Write(bytes, 0, bytes.Length);
                        process.StandardInput.Close();
                    }
                    var elapsed = Stopwatch.StartNew();
                    while (!process.WaitForExit(200))
                    {
                        token.ThrowIfCancellationRequested();
                        if (timeout != TimeSpan.Zero && elapsed.Elapsed > timeout)
                            throw new TimeoutException("提取超时，可稍后重试。");
                    }
                    process.WaitForExit(); // Drain async handlers before reading the last error.
                    if (process.ExitCode != 0)
                        throw new InvalidOperationException(String.IsNullOrEmpty(lastError)
                            ? "任务异常退出，代码 " + process.ExitCode : lastError);
                }
                finally
                {
                    if (!process.HasExited)
                    {
                        try { process.Kill(); }
                        catch (InvalidOperationException) { }
                        process.WaitForExit(5000);
                    }
                }
            }
        }

        public Task Fetch(Video video, string owner, CancellationToken token)
        {
            return Task.Run(() => {
                if (store.Has(video.Id)) return;
                // Each child writes to its own scratch folder. A killed process cannot
                // leave a half-published pair blocking future retries in the real stage.
                string job = Path.Combine(paths.Root, "job-" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(job);
                try
                {
                    Run(paths.Node, new[] { "-", video.Id, owner, job }, DouyinPage.Fetch,
                        TimeSpan.FromSeconds(135), token);
                    var file = Path.Combine(job, video.Id + ".mp4");
                    store.AcceptDownload(video.Id, File.ReadAllText(file + ".title"), file);
                }
                finally
                {
                    try { Directory.Delete(job, true); }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                }
            }, token);
        }

        public Task Transcribe(string[] files, string output, IProgress<string> progress, CancellationToken token)
        {
            return Task.Run(() => {
                if (!File.Exists(paths.Transcriber))
                    throw new FileNotFoundException("缺少 tools/transcribe/transcribe.py，请从项目目录启动。");
                string manifest = Path.Combine(paths.Root, Guid.NewGuid().ToString("N") + ".json");
                try
                {
                    File.WriteAllText(manifest, new JavaScriptSerializer().Serialize(files), Encoding.UTF8);
                    Run(paths.Python, new[] { paths.Transcriber, "--manifest", manifest, "--output",
                        output, "--model", paths.Model, "--prompt=" + paths.Prompt }, null, TimeSpan.Zero, token, progress);
                    File.WriteAllText(Path.Combine(paths.Root, "library.txt"),
                        Path.GetFullPath(Path.Combine(output, "本地导入")), Encoding.UTF8);
                }
                finally { File.Delete(manifest); }
            }, token);
        }
    }
}
