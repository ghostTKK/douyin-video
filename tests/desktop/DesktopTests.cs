using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace Yingji
{
    internal static class DesktopTests
    {
        private const string Id = "7420000000000000001";
        private static void Check(bool ok, string message)
        {
            if (!ok) throw new Exception(message);
        }

        private static void Domain(string root)
        {
            var profile = DouyinPage.FromClipboard("请查看 https://www.douyin.com/user/test_1?abc 主页");
            Check(DouyinPage.Owner(profile) == "test_1", "owner");
            Check(DouyinPage.FromClipboard("分享 https://v.douyin.com/link-A/ 看").Host == "v.douyin.com", "short URL");
            foreach (string url in new[] { "http://douyin.com/user/test", "https://www.douyin.com:8081/user/test",
                "https://douyin.com.evil.test/user/test", "https://www.douyin.com/user/test?modal_id=123",
                "https://www.douyin.com/user/test/other" })
                Check(DouyinPage.Owner(new Uri(url)) == "", "wrong owner " + url);
            var older = new Video(new Card { id = Id, date = "2022-05-02", title = "早" });
            var newer = new Video(new Card { id = "7420000000000000002", date = "2023-06-05", title = "<script>" });
            var ordered = Video.Sort(new[] { newer, older }, true);
            Check(ordered[0] == newer && Video.Sort(ordered, false)[0] == older, "sort");
            Check(new Video(new Card { id = Id }).Estimated, "date estimate");
            newer.Set(Step.FetchFailed, "失败 & \"重试\"");
            older.Set(Step.Saved);
            Check(!older.Selected && !older.CanFetch && newer.CanFetch && newer.Failed, "transitions");
            var paths = new AppPaths(root);
            FailureReport.Write(paths.Report, ordered, "<account>", true);
            var html = File.ReadAllText(paths.Report);
            Check(!html.Contains("<script>") && html.Contains("&lt;script&gt;") && html.Contains("&lt;account&gt;")
                && html.Contains("未保存 1 条") && !html.Contains(older.Id), "report escaping");
            newer.Set(Step.SaveFailed);
            Check(newer.Ready && !newer.CanFetch && newer.Failed, "retry save");
            newer.Set(Step.Saved);
            FailureReport.Write(paths.Report, ordered, "test", true);
            Check(File.ReadAllText(paths.Report).Contains("未保存 0 条"), "stale report");
            paths.SetFolder(root);
            paths.SetTranscription("tiny", "映集，字幕");
            try
            {
                paths.SetTranscription("invalid<model", "错误设置");
                throw new Exception("invalid model accepted");
            }
            catch (ArgumentException) { }
            var again = new AppPaths(root);
            Check(again.Folder == root && again.Prompt == "映集，字幕", "settings");
            Check(DouyinPage.Fetch.Contains("function stage") && DouyinPage.Script("test", "a").Contains("function scan"), "embedded resources");
        }

        private static T Find<T>(Control parent, string text = null) where T : Control
        {
            foreach (Control child in parent.Controls)
            {
                if (child is T && (text == null || text == child.Text)) return (T)child;
                var value = Find<T>(child, text);
                if (value != null) return value;
            }
            return null;
        }

        private static async Task TestBrowser(MainWindow view)
        {
            var web = Find<WebView2>(view);
            for (int i = 0; i < 150 && web.CoreWebView2 == null; i++) await Task.Delay(100);
            var core = web.CoreWebView2;
            Check(core != null, "WebView2 failed to initialize");
            var doc = "<!doctype html><meta charset=utf-8><h1>示例账号</h1>" +
                "<div data-e2e='user-post-list'><a href='/video/" + Id + "' title='示例作品'>播放</a></div>";
            // Serve a local fixture for every request, including icons and redirects.
            core.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All);
            core.WebResourceRequested += (s, e) => {
                var body = new MemoryStream(Encoding.UTF8.GetBytes(doc));
                e.Response = core.Environment.CreateWebResourceResponse(body, 200, "OK", "Content-Type: text/html; charset=utf-8");
            };
            var loaded = new TaskCompletionSource<bool>();
            core.NavigationCompleted += (s, e) => loaded.TrySetResult(e.IsSuccess);
            Find<TextBox>(view).Text = "https://www.douyin.com/user/test/";
            Find<Button>(view, "打开主页").PerformClick();
            if (await Task.WhenAny(loaded.Task, Task.Delay(8000)) != loaded.Task || !loaded.Task.Result)
                throw new Exception("fixture navigation failed");
            var result = await core.ExecuteScriptAsync(DouyinPage.Script("test", "OWNER\n\"MODE"));
            var page = new JavaScriptSerializer().Deserialize<ProfilePage>(result);
            Check(page != null && page.rows.Single().id == Id && page.rows[0].title == "示例作品", "WebView2 scan: " + result);
            var list = Find<ListView>(view);
            Find<Button>(view, "扫描作品").PerformClick();
            for (int i = 0; i < 40 && list.Items.Count == 0; ++i) await Task.Delay(100);
            Check(list.Visible && list.Items.Count == 1 && list.CheckedItems.Count == 1, "scan selection");
            Find<Button>(view, "停止任务").PerformClick();
            for (int i = 0; i < 40 && !list.Enabled; ++i) await Task.Delay(100);
            Check(list.Enabled && Find<Button>(view, "① 提取选中").Enabled, "stop and resume");
            Find<Button>(view, "取消全选").PerformClick();
            Check(list.CheckedItems.Count == 0 && !Find<Button>(view, "① 提取选中").Enabled, "deselect");
            Find<Button>(view, "全选").PerformClick();
            Check(list.CheckedItems.Count == 1, "select all");
            Console.WriteLine("PASS WebView2 + embedded JS on a locally served fixture");
        }

        private static void Window(string directory, bool browser)
        {
            Application.EnableVisualStyles();
            Exception failure = null;
            using (var view = new MainWindow(new AppPaths(directory)))
            {
                view.ShowInTaskbar = false;
                view.Opacity = 0;
                view.StartPosition = FormStartPosition.Manual;
                view.Location = new Point(-4500, 0);
                if (!browser)
                {
                    // Create native controls without firing Shown or starting WebView2.
                    var handle = view.Handle;
                    Check(handle != IntPtr.Zero && Find<ListView>(view) != null, "form controls");
                    return;
                }
                view.Shown += async (s, e) => {
                    try
                    {
                        foreach (var size in new[] { new Size(1080, 680), new Size(1360, 810) })
                        {
                            view.ClientSize = size;
                            view.PerformLayout();
                            await Task.Delay(120);
                            using (var image = new Bitmap(view.Width, view.Height))
                            {
                                view.DrawToBitmap(image, new Rectangle(0, 0, image.Width, image.Height));
                                image.Save(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "window-" + size.Width + ".png"),
                                    System.Drawing.Imaging.ImageFormat.Png);
                            }
                        }
                        await TestBrowser(view);
                    }
                    catch (Exception error) { failure = error; }
                    finally { view.Close(); }
                };
                Application.Run(view);
            }
            if (failure != null) throw failure;
        }

        [STAThread]
        public static int Main(string[] args)
        {
            var root = Path.Combine(Path.GetTempPath(), "yingji-test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                Domain(root);
                Console.WriteLine("PASS URL, date, state, report, settings, resources");
                StorageTests.Run(root);
                Console.WriteLine("PASS MP4 staging, collisions, record verification and recovery");
                WorkerTests.Run(root);
                Console.WriteLine("PASS C# -> Node stdin -> staging, HTTP failures, cancellation");
                if (args.Contains("--speech"))
                {
                    string sample = Path.GetFullPath("artifacts/transcribe-smoke/demo.mp4");
                    var paths = new AppPaths(root);
                    new Workers(paths, new VideoStore(root)).Transcribe(new[] { sample }, root, null, CancellationToken.None)
                        .GetAwaiter().GetResult();
                    foreach (string file in new[] { "studio.metadata.json", "video.transcript.txt", "video.srt", "video.transcript.json" })
                        Check(Directory.GetFiles(Path.Combine(root, "本地导入"), file, SearchOption.AllDirectories).Length == 1, file);
                    Check(File.ReadAllText(Path.Combine(root, "library.txt")) == Path.Combine(root, "本地导入"), "library location");
                    var textFile = Directory.GetFiles(Path.Combine(root, "本地导入"), "video.transcript.txt", SearchOption.AllDirectories).Single();
                    Check(!String.IsNullOrWhiteSpace(File.ReadAllText(textFile)), "empty speech result");
                    Console.WriteLine("PASS C# -> Python -> local model -> TXT/SRT/JSON");
                }
                Window(Path.Combine(root, "window"), args.Contains("--browser"));
                Console.WriteLine("PASS Windows Forms");
                return 0;
            }
            catch (Exception error) { Console.Error.WriteLine(error); return 1; }
            finally
            {
                for (int i = 0; i < 20; i++)
                {
                    try { Directory.Delete(root, true); break; }
                    catch (IOException) { Thread.Sleep(150); }
                    catch (UnauthorizedAccessException) { Thread.Sleep(150); }
                }
                if (Directory.Exists(root)) Console.Error.WriteLine("Temporary test directory still in use: " + root);
            }
        }
    }
}
