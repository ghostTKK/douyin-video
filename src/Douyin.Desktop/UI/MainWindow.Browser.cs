using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using Microsoft.Web.WebView2.Core;

namespace Yingji
{
    internal sealed partial class MainWindow
    {
        private readonly JavaScriptSerializer json = new JavaScriptSerializer();
        private Video preview;
        private string verifiedTitle;
        private CoreWebView2DownloadOperation download;
        private int navigation;

        private async void InitializeBrowser(object sender, EventArgs args)
        {
            try
            {
                var env = await CoreWebView2Environment.CreateAsync(null, paths.Browser);
                if (IsDisposed) return;
                await web.EnsureCoreWebView2Async(env);
                if (IsDisposed) return;
                var core = web.CoreWebView2;
                core.IsMuted = true;
                core.DownloadStarting += DownloadStarting;
                core.NavigationStarting += (s, e) => { verifiedTitle = null; navigation++; };
                core.SourceChanged += (s, e) => UpdateControls();
                core.NavigationCompleted += NavigationCompleted;
                core.NewWindowRequested += (s, e) => {
                    e.Handled = true;
                    Uri uri;
                    if (!Busy && Uri.TryCreate(e.Uri, UriKind.Absolute, out uri) && DouyinPage.Owner(uri) != "")
                    {
                        ResetPreview();
                        web.Source = uri;
                    }
                };
                ready = true;
                Say("仅保存有权下载的作品。需要登录或验证时，请在右侧网页自行完成。");
            }
            catch (Exception error)
            {
                Say("浏览器初始化失败，仍可使用本地转写和临时区。请检查 WebView2 运行时。 " + error.Message);
            }
        }

        private void ResetPreview()
        {
            preview = null;
            verifiedTitle = null;
            navigation++;
        }

        private void OpenProfile()
        {
            var link = DouyinPage.FromClipboard(url.Text);
            ResetPreview();
            owner = "";
            home = null;
            rows.Clear();
            account.Text = "";
            intro.Visible = false;
            web.Visible = true;
            web.Source = link;
            Draw();
            Say("等待右侧加载作品列表，确认是目标账号后点击「扫描作品」。");
        }

        private async Task Scan(CancellationToken token)
        {
            owner = DouyinPage.Owner(web.Source);
            if (owner.Length == 0) throw new InvalidOperationException("请打开账号主页并关闭弹出的作品。");
            home = web.Source;
            rows.Clear();
            account.Text = "";
            Draw();
            int idle = 0;
            for (int round = 0; round < 160 && idle < 5; ++round)
            {
                token.ThrowIfCancellationRequested();
                if (DouyinPage.Owner(web.Source) != owner) break;
                int count = rows.Count;
                string result = await web.CoreWebView2.ExecuteScriptAsync(DouyinPage.Script(owner, account.Text));
                token.ThrowIfCancellationRequested();
                if (DouyinPage.Owner(web.Source) != owner) break;
                var page = json.Deserialize<ProfilePage>(result);
                if (page == null || page.rows == null) throw new InvalidDataException("无法读取主页，请刷新后重试。");
                if (!String.IsNullOrEmpty(page.reason)) { Say(page.reason); return; }
                if (account.Text.Length == 0 && !String.IsNullOrWhiteSpace(page.name) && !page.name.Contains("验证"))
                    account.Text = page.name;
                foreach (var card in page.rows)
                {
                    Video existing;
                    if (rows.TryGetValue(card.id, out existing))
                    {
                        if (existing.State == Step.Waiting && String.IsNullOrEmpty(existing.Card.raw) && !String.IsNullOrEmpty(card.raw))
                        {
                            existing.Title = card.title;
                            existing.Card.raw = card.raw;
                            existing.Card.trusted = card.trusted;
                        }
                        continue;
                    }
                    var video = new Video(card);
                    if (store.Has(video.Id))
                    {
                        video.Title = store.ReadTitle(video.Id);
                        video.Set(Step.Staged);
                    }
                    rows.Add(video.Id, video);
                }
                idle = count == rows.Count ? idle + 1 : 0;
                if (idle == 0) Draw();
                Say("正在向下浏览，已发现 " + rows.Count + " 条作品。可随时停止。");
                await Task.Delay(1200, token);
            }
            Say(rows.Count == 0 ? "未找到视频，请确认网页已登录并切换到作品页签。" :
                "共读取 " + rows.Count + " 条可见作品，可能未覆盖全部作品。请核对作者与勾选范围，≈ 表示估算日期。");
        }

        private void Preview()
        {
            if (!ready || Busy || list.SelectedItems.Count == 0 || owner == "") return;
            var video = (Video)list.SelectedItems[0].Tag;
            if (!video.CanFetch) { Say("这条作品已提取或已保存。"); return; }
            ResetPreview();
            preview = video;
            web.Source = DouyinPage.Detail(video);
            Say("正在核对作品信息，确认后可使用网页提供的下载功能。");
        }

        private bool AtDetail(Video video)
        {
            return video != null && preview == video && !Busy && web.Source != null &&
                web.Source.GetLeftPart(UriPartial.Path).TrimEnd('/') == DouyinPage.Detail(video).AbsoluteUri &&
                !web.Source.Query.Contains("modal_id");
        }

        private async void NavigationCompleted(object sender, CoreWebView2NavigationCompletedEventArgs args)
        {
            if (IsDisposed) return;
            UpdateControls();
            int version = navigation;
            var video = preview;
            if (!AtDetail(video)) return;
            try
            {
                string reason = "未获取完整标题";
                for (int attempt = 0; attempt < 6; ++attempt)
                {
                    if (IsDisposed || version != navigation || !AtDetail(video)) return;
                    var result = await web.CoreWebView2.ExecuteScriptAsync(DouyinPage.Script(owner, account.Text, video));
                    if (IsDisposed || version != navigation || !AtDetail(video)) return;
                    var evidence = json.Deserialize<Caption>(result);
                    if (evidence != null && !String.IsNullOrWhiteSpace(evidence.title))
                    {
                        verifiedTitle = evidence.title;
                        Say("已核对作品，可使用网页提供的下载功能，完成后请从临时区保存。");
                        return;
                    }
                    if (evidence != null && !String.IsNullOrEmpty(evidence.reason)) reason = evidence.reason;
                    await Task.Delay(700);
                }
                if (!IsDisposed && version == navigation && AtDetail(video)) Say(reason + "，请检查作品详情。");
            }
            catch (Exception error) { if (version == navigation) Say(error.Message); }
        }

        private void DownloadStarting(object sender, CoreWebView2DownloadStartingEventArgs e)
        {
            e.Cancel = true;
            var video = preview;
            if (!AtDetail(video) || String.IsNullOrEmpty(verifiedTitle))
            {
                Say("无法核对作者或原标题。请双击列表中的作品，等待核对完成。");
                return;
            }
            var operation = e.DownloadOperation;
            if (!(operation.MimeType ?? "").StartsWith("video/mp4", StringComparison.OrdinalIgnoreCase) &&
                !e.ResultFilePath.EndsWith(".mp4", StringComparison.OrdinalIgnoreCase))
            {
                Say("仅支持保存 MP4 视频。");
                return;
            }

            string temp = Path.Combine(paths.Root, Guid.NewGuid().ToString("N") + ".mp4");
            string title = verifiedTitle;
            e.ResultFilePath = temp;
            e.Handled = true;
            e.Cancel = false;
            download = operation;
            video.Set(Step.Extracting);
            Draw();
            EventHandler<object> changed = null;
            changed = async (s, a) => {
                if (operation != download || operation.State == CoreWebView2DownloadState.InProgress) return;
                operation.StateChanged -= changed;
                try
                {
                    if (operation.State != CoreWebView2DownloadState.Completed)
                        throw new IOException("下载已停止或中断。");
                    await Task.Run(() => store.AcceptDownload(video.Id, title, temp));
                    video.Title = title;
                    video.Set(Step.Staged);
                    Say("已暂存 " + title);
                }
                catch (Exception error)
                {
                    video.Set(Step.FetchFailed, error.Message);
                    Say(error.Message);
                }
                finally
                {
                    try { File.Delete(temp); }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                    download = null;
                    ResetPreview();
                    Draw();
                    SaveReport();
                    if (closing) Close();
                }
            };
            operation.StateChanged += changed;
        }
    }
}
