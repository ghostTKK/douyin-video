using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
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

        [DllImport("gdi32.dll")]
        private static extern IntPtr CreateRectRgn(int left, int top, int right, int bottom);
        [DllImport("gdi32.dll")]
        private static extern bool DeleteObject(IntPtr handle);
        [DllImport("user32.dll")]
        private static extern int GetWindowRgn(IntPtr hwnd, IntPtr region);
        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll")]
        private static extern IntPtr GetWindow(IntPtr hwnd, int command);
        [DllImport("user32.dll")]
        private static extern int GetWindowLong(IntPtr hwnd, int index);
        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hwnd, out WindowRect bounds);

        [StructLayout(LayoutKind.Sequential)]
        private struct WindowRect { public int Left, Top, Right, Bottom; }

        private static Region WindowRegion(Control view)
        {
            var handle = CreateRectRgn(0, 0, 0, 0);
            Check(handle != IntPtr.Zero, "create window region");
            try
            {
                return GetWindowRgn(view.Handle, handle) == 0
                    ? new Region(new Rectangle(Point.Empty, view.Size))
                    : Region.FromHrgn(handle);
            }
            finally { DeleteObject(handle); }
        }

        private static void CheckFrame(FramedForm view)
        {
            var handle = view.FrameHandle;
            Check(IsWindowVisible(handle), "missing window frame");
            Check(GetWindow(handle, 4) == view.Handle, "unexpected frame owner"); // GW_OWNER
            const int layered = 0x80000, transparent = 0x20, noActivate = 0x8000000;
            const int required = layered | transparent | noActivate;
            Check((GetWindowLong(handle, -20) & required) == required, "frame must be layered, click-through and nonactivating");
            WindowRect rect;
            Check(GetWindowRect(handle, out rect), "read frame bounds");
            var actual = Rectangle.FromLTRB(rect.Left, rect.Top, rect.Right, rect.Bottom);
            var expected = Rectangle.Inflate(view.Bounds, WindowFrame.Padding, WindowFrame.Padding);
            Check(actual == expected, "frame bounds " + actual + " expected " + expected);
        }

        private static void CheckFramePixels(Bitmap frame, Bitmap window)
        {
            int x = frame.Width / 2, pad = WindowFrame.Padding;
            Check(frame.GetPixel(x, frame.Height / 2).A == 0, "frame center is not transparent");
            var shadow = Enumerable.Range(frame.Height - pad, pad).Select(y => frame.GetPixel(x, y).A).ToArray();
            Check(shadow.First() > shadow.Last() && shadow.Distinct().Count() >= 4, "missing soft shadow falloff");
            // Sample the composite so a jagged opaque body cannot hide the antialiased rim.
            int threshold = shadow.Max();
            foreach (int dx in new[] { 1, -1 })
            foreach (int dy in new[] { 1, -1 })
            {
                int left = dx == 1 ? 0 : window.Width - 1, top = dy == 1 ? 0 : window.Height - 1;
                var levels = from i in Enumerable.Range(0, 16)
                             from j in Enumerable.Range(0, 16)
                             let alpha = window.GetPixel(left + dx * i, top + dy * j).A
                             where alpha > threshold && alpha < 255
                             select alpha;
                Check(levels.Distinct().Count() >= 2, "missing antialiasing at " + left + "," + top);
            }
        }

        private static void SavePng(Bitmap image, string name)
        {
            image.Save(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", name + ".png"),
                System.Drawing.Imaging.ImageFormat.Png);
        }

        private static void Snapshot(FramedForm view, string name, string preview = null)
        {
            int pad = WindowFrame.Padding;
            using (var image = new Bitmap(view.Width, view.Height))
            using (var frame = view.RenderFrame())
            using (var composite = new Bitmap(frame.Width, frame.Height))
            {
                Check(frame.Size == new Size(view.Width + 2 * pad, view.Height + 2 * pad), "frame bitmap dimensions");
                view.DrawToBitmap(image, new Rectangle(0, 0, image.Width, image.Height));
                // DrawToBitmap ignores the native window clip.
                using (var visible = WindowRegion(view))
                using (var graphics = Graphics.FromImage(composite))
                {
                    visible.Translate(pad, pad);
                    graphics.Clip = visible;
                    graphics.DrawImageUnscaled(image, pad, pad);
                    graphics.ResetClip();
                    graphics.DrawImageUnscaled(frame, 0, 0);
                }
                using (var window = composite.Clone(new Rectangle(pad, pad, view.Width, view.Height), image.PixelFormat))
                {
                    CheckFramePixels(frame, window);
                    SavePng(window, name);
                }
                if (preview == null) return;
                const int margin = 24;
                using (var scene = new Bitmap(composite.Width + 2 * margin, composite.Height + 2 * margin))
                {
                    using (var graphics = Graphics.FromImage(scene))
                    {
                        graphics.Clear(Color.FromArgb(220, 228, 239));
                        graphics.DrawImageUnscaled(composite, margin, margin);
                    }
                    SavePng(scene, preview);
                }
            }
        }

        private static async Task TestSettings(MainWindow view, string directory)
        {
            using (var dialog = view.CreateSpeechDialog())
            {
                dialog.Opacity = 0;
                dialog.StartPosition = FormStartPosition.Manual;
                dialog.Location = new Point(-4800, 0);
                dialog.Show(view);
                await Task.Delay(80);
                CheckEdges(view, "settings opened");
                CheckCorners(dialog, false);
                Snapshot(dialog, "window-settings", "window-settings-shadow");
                Find<Button>(dialog, "small").PerformClick();
                var model = dialog.Controls.Find("模型名称或本地目录", true).Single();
                Check(model.Text == "small", "model shortcut");
                model.Text = "invalid<path";
                Find<Button>(dialog, "保存设置").PerformClick();
                Check(dialog.DialogResult == DialogResult.None, "settings validation");
                Find<Button>(dialog, "tiny").PerformClick();
                dialog.Controls.Find("专业词汇", true).Single().Text = "演示";
                Find<Button>(dialog, "保存设置").PerformClick();
                Check(dialog.DialogResult == DialogResult.OK && new AppPaths(directory).Prompt == "演示", "save model");
                dialog.Close();
            }
            CheckEdges(view, "settings closed");
            Console.WriteLine("PASS custom settings sheet, presets, validation and save");
        }

        private static async Task TestBrowser(MainWindow view)
        {
            var web = Find<WebView2>(view);
            for (int i = 0; i < 150 && web.CoreWebView2 == null; i++) await Task.Delay(100);
            var core = web.CoreWebView2;
            Check(core != null, "WebView2 failed to initialize");
            view.ClientSize = new Size(1280, 790);
            view.PerformLayout();
            await Task.Delay(100);
            Snapshot(view, "window-ready", "window-shadow");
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
            view.Controls.Find("主页链接", true).Single().Text = "https://www.douyin.com/user/test/";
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
            Check(list.Enabled && Find<Button>(view, "提取选中").Enabled, "stop and resume");
            Find<Button>(view, "取消全选").PerformClick();
            Check(list.CheckedItems.Count == 0 && !Find<Button>(view, "提取选中").Enabled, "deselect");
            Find<Button>(view, "全选").PerformClick();
            Check(list.CheckedItems.Count == 1, "select all");
            var sort = Find<CheckBox>(view, "最新在前");
            sort.Checked = true;
            await Task.Delay(150);
            Check(list.CheckedItems.Count == 1, "sort switch keeps selection");
            Snapshot(view, "window-selected");
            Console.WriteLine("PASS WebView2 + embedded JS on a locally served fixture");
        }

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll")]
        private static extern IntPtr GetWindowDC(IntPtr hwnd);
        [DllImport("user32.dll")]
        private static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);
        [DllImport("gdi32.dll")]
        private static extern int GetPixel(IntPtr dc, int x, int y);

        // DrawToBitmap and Refresh repaint the client area, hiding a native
        // border drawn over it. Sample the live window before either runs.
        private static void CheckEdges(MainWindow view, string stage)
        {
            var dc = GetWindowDC(view.Handle);
            Check(dc != IntPtr.Zero, "window DC unavailable");
            try
            {
                int x = view.Width / 2, y = view.Height / 2;
                int canvas = ColorTranslator.ToWin32(view.BackColor);
                foreach (var point in new[] { new Point(x, 3), new Point(3, y),
                    new Point(view.Width - 4, y), new Point(x, view.Height - 4) })
                {
                    int pixel = GetPixel(dc, point.X, point.Y);
                    Check(pixel == canvas, "unexpected frame after " + stage + " at " + point +
                        ": " + pixel.ToString("X6") + " expected " + canvas.ToString("X6"));
                }
            }
            finally { ReleaseDC(view.Handle, dc); }
        }

        private static void TestFrameActivation(MainWindow view)
        {
            const int wmNcActivate = 0x86, wmNcPaint = 0x85;
            Check(SendMessage(view.Handle, wmNcActivate, IntPtr.Zero, IntPtr.Zero) != IntPtr.Zero,
                "window rejected deactivation");
            CheckEdges(view, "deactivation");
            SendMessage(view.Handle, wmNcActivate, (IntPtr)1, IntPtr.Zero);
            CheckEdges(view, "activation");
            SendMessage(view.Handle, wmNcPaint, (IntPtr)1, IntPtr.Zero);
            CheckEdges(view, "non-client repaint");
        }

        private static int Hit(Form view, int x, int y)
        {
            var pt = view.PointToScreen(new Point(x, y));
            return SendMessage(view.Handle, 0x84, IntPtr.Zero, (IntPtr)((pt.Y << 16) | (pt.X & 0xffff))).ToInt32();
        }

        private static void CheckCorners(FramedForm view, bool resizable = true)
        {
            CheckFrame(view);
            using (var visible = WindowRegion(view))
            {
                var hits = new[] { 13, 14, 16, 17 }; // HTTOPLEFT, HTTOPRIGHT, HTBOTTOMLEFT, HTBOTTOMRIGHT
                for (int i = 0; i < hits.Length; i++)
                {
                    int x = i % 2 == 0 ? 0 : view.Width - 1, y = i < 2 ? 0 : view.Height - 1;
                    int dx = x == 0 ? 1 : -1, dy = y == 0 ? 1 : -1;
                    Check(!visible.IsVisible(x, y) && visible.IsVisible(x + 9 * dx, y + 9 * dy),
                        "rounded corner at " + x + "," + y + " in " + view.Bounds + " " + view.WindowState +
                        " extreme=" + visible.IsVisible(x, y) + " inner=" + visible.IsVisible(x + 9 * dx, y + 9 * dy));
                    Check(visible.IsVisible(x, view.Height / 2) && visible.IsVisible(view.Width / 2, y),
                        "clipped edge at " + x + "," + y);
                    if (!resizable) continue;
                    for (int d = 6; d <= 9; d++)
                    {
                        int px = x + d * dx, py = y + d * dy;
                        if (visible.IsVisible(px, py))
                            Check(Hit(view, px, py) == hits[i], "diagonal resize at " + px + "," + py);
                    }
                }
            }
        }

        private static async Task TestChrome(MainWindow view)
        {
            TestFrameActivation(view);
            Check(view.FormBorderStyle == FormBorderStyle.None, "native caption");
            var max = (Button)view.Controls.Find("最大化", true).Single();
            Check(max.Parent.Width == view.Width, "header width " + max.Parent.Width + " vs window " + view.Width);
            Check(view.ClientSize == view.Size, "unexpected non-client area " + view.ClientSize + " vs " + view.Size);
            Check((GetWindowLong(view.Handle, -16) & 0x40000) != 0, "missing sizing frame");
            Check(Hit(view, 400, 30) == 2 && Hit(view, 400, 2) == 12, "drag and resize hit tests");
            view.Location = new Point(view.Left - 52, view.Top + 27);
            await Task.Delay(100);
            CheckFrame(view);
            var frame = view.FrameHandle;
            var normalSize = view.Size;
            max.PerformClick();
            await Task.Delay(100);
            Check(view.WindowState == FormWindowState.Maximized && max.AccessibleName == "还原", "maximize");
            CheckEdges(view, "maximize");
            Check(!IsWindowVisible(frame), "frame visible while maximized");
            Check(view.Bounds == Screen.FromHandle(view.Handle).WorkingArea, "maximized bounds: " +
                view.Bounds + " expected " + Screen.FromHandle(view.Handle).WorkingArea);
            using (var visible = WindowRegion(view))
            using (var full = new Region(new Rectangle(Point.Empty, view.Size)))
            using (var graphics = view.CreateGraphics())
                Check(visible.Equals(full, graphics), "maximized window must be rectangular");
            SendMessage(view.Handle, 0xA3, (IntPtr)2, IntPtr.Zero);
            await Task.Delay(100);
            Check(view.WindowState == FormWindowState.Normal && max.AccessibleName == "最大化", "double click restore");
            Check(view.Size == normalSize, "restored size " + view.Size + " expected " + normalSize);
            CheckEdges(view, "restore from maximized");
            Check((GetWindowLong(view.Handle, -16) & 0x40000) != 0, "sizing frame lost after restore");
            CheckCorners(view);
            frame = view.FrameHandle;
            ((Button)view.Controls.Find("最小化", true).Single()).PerformClick();
            await Task.Delay(100);
            Check(view.WindowState == FormWindowState.Minimized, "minimize");
            Check(!IsWindowVisible(frame), "frame visible while minimized");
            view.WindowState = FormWindowState.Normal;
            await Task.Delay(100);
            Check(view.WindowState == FormWindowState.Normal, "restore from minimized");
            Check(view.Size == normalSize, "size after unminimizing " + view.Size + " expected " + normalSize);
            CheckEdges(view, "restore from minimized");
            CheckCorners(view);
            Console.WriteLine("PASS rounded frame, antialiasing, shadow, move, maximize, restore, minimize and edge hit tests");
        }

        private static async Task TestSaveLocation(MainWindow view, string directory)
        {
            var input = (TextBox)view.Controls.Find("保存位置", true).Single();
            Check(!input.ReadOnly && Find<Button>(view, "选择目录").Enabled, "save path not editable");
            string output = Path.Combine(directory, "自定义 保存位置");
            string source = Path.Combine(directory, "fixture.mp4");
            File.WriteAllBytes(source, StorageTests.Sample(7));
            var store = new VideoStore(directory);
            store.AcceptDownload(Id, "样本", source);
            Find<Button>(view, "查看临时区").PerformClick();
            var save = Find<Button>(view, "保存视频 (1)");
            Check(save != null && save.Enabled, "no staged sample");
            Snapshot(view, "window-staged");
            input.Text = @"..\relative";
            save.PerformClick();
            Check(store.Has(Id) && !File.Exists(Path.Combine(directory, "output.txt")), "invalid location fallback");
            input.Text = "\"" + output + "\"";
            save.PerformClick();
            for (int i = 0; i < 80 && input.ReadOnly; ++i) await Task.Delay(50);
            Check(!store.Has(Id) && File.Exists(Path.Combine(output, "样本.mp4")), "save to typed location");
            Check(input.Text == output && new AppPaths(directory).Folder == output, "persist typed location");
            Console.WriteLine("PASS edited destination -> export without dialog -> persisted location");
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
                        var header = view.Controls.Find("最大化", true).Single().Parent;
                        Check(header.Width == view.Width, "initial header width " + header.Width + " vs " + view.Width);
                        foreach (var size in new[] { new Size(1080, 680), new Size(1360, 810) })
                        {
                            view.ClientSize = size;
                            view.PerformLayout();
                            await Task.Delay(120);
                            CheckEdges(view, "resize");
                            CheckCorners(view);
                            Snapshot(view, "window-" + size.Width);
                        }
                        await TestChrome(view);
                        await TestSettings(view, directory);
                        Console.WriteLine("PASS live window edges after resize, focus changes and closing settings");
                        await TestBrowser(view);
                        await TestSaveLocation(view, directory);
                    }
                    catch (Exception error) { failure = error; }
                    finally
                    {
                        if (failure == null) ((Button)view.Controls.Find("关闭", true).Single()).PerformClick();
                        if (!view.IsDisposed)
                        {
                            if (failure == null) failure = new Exception("close button");
                            view.Close();
                        }
                    }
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
                FolderTests.Run(root);
                Console.WriteLine("PASS custom save location, validation and persistence");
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
