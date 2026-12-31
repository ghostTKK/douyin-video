using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Yingji
{
    internal sealed partial class MainWindow : Form
    {
        private readonly AppPaths paths;
        private readonly Workers workers;
        private readonly VideoStore store;
        private readonly Dictionary<string, Video> rows = new Dictionary<string, Video>();
        private CancellationTokenSource active;
        private string owner = "";
        private Uri home;
        private bool drawing, ready, closing;
        private bool Busy { get { return active != null || download != null; } }
        private Video[] Sorted { get { return Video.Sort(rows.Values, reverse.Checked); } }

        public MainWindow(AppPaths paths)
        {
            this.paths = paths;
            store = new VideoStore(paths.Root);
            workers = new Workers(paths, store);
            BuildWindow();
            Say("正在准备浏览器。仅保存有权下载的作品。");
            Shown += InitializeBrowser;
            FormClosing += (s, e) => {
                if (!Busy || e.CloseReason != CloseReason.UserClosing) return;
                closing = true;
                e.Cancel = true;
                Stop();
            };
            FormClosed += (s, e) => { list.SmallImageList.Dispose(); };
        }

        private static void OpenPath(string path)
        {
            if (!Directory.Exists(path) && !File.Exists(path))
                throw new FileNotFoundException("未找到目标，请先保存或生成清单。");
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }

        private void Say(string text)
        {
            if (IsDisposed) return;
            status.Text = text;
            UpdateControls();
        }

        private void UpdateControls()
        {
            bool idle = !Busy;
            bool online = idle && ready;
            var selected = rows.Values.Where(v => v.Selected).ToArray();
            int pendingSave = selected.Count(v => v.Ready);
            int failed = rows.Values.Count(v => v.Failed);
            counts.Text = String.Format("作品 {0}     /    已选 {1}     /    已提取 {2}     /    已保存 {3}",
                rows.Count, selected.Length, rows.Values.Count(v => v.Ready), rows.Values.Count(v => v.State == Step.Saved));
            empty.Visible = rows.Count == 0;
            list.Visible = rows.Count > 0;
            list.Enabled = all.Enabled = none.Enabled = idle && rows.Count > 0;
            open.Enabled = online;
            paste.Enabled = reverse.Enabled = transcribe.Enabled = settings.Enabled = local.Enabled = restore.Enabled = idle;
            scan.Enabled = online && web.Source != null && DouyinPage.Owner(web.Source) != "";
            homeButton.Enabled = online && home != null;
            stop.Enabled = !idle;
            url.ReadOnly = !idle;
            report.Enabled = idle && (failed > 0 || (rows.Count == 0 && File.Exists(LastReport)));
            report.Text = rows.Count == 0 ? "上次未保存清单" : "未保存清单 (" + failed + ")";
            extract.Enabled = idle && owner != "" && selected.Any(v => v.CanFetch);
            extract.Text = selected.Any(v => v.State == Step.FetchFailed) && !selected.Any(v => v.State == Step.Waiting)
                ? "① 重试提取" : "① 提取选中";
            save.Enabled = idle && pendingSave > 0;
            save.Text = "② 保存到… (" + pendingSave + ")";
        }

        private void Draw()
        {
            int first = !list.Visible || list.TopItem == null ? 0 : list.TopItem.Index;
            drawing = true;
            list.BeginUpdate();
            try
            {
                list.Items.Clear();
                int number = 0;
                foreach (var v in Sorted)
                {
                    string day = v.Published == DateTime.MinValue ? "未知" :
                        (v.Estimated ? "≈" : "") + v.Published.ToString("yy-MM-dd");
                    var item = new ListViewItem(new[] { (++number).ToString("0000"), v.Title, day, v.Status }) {
                        Tag = v, Checked = v.Selected, UseItemStyleForSubItems = false,
                        BackColor = v.Failed ? Color.MistyRose : number % 2 == 0 ? Canvas : Color.White,
                        ToolTipText = v.Title + "\n" + v.Id + "　" + (v.Error ?? v.Status)
                    };
                    item.SubItems[3].ForeColor = v.Failed ? Color.Firebrick :
                        v.Ready || v.State == Step.Saved ? Color.SeaGreen : Gray;
                    list.Items.Add(item);
                }
            }
            finally
            {
                list.EndUpdate();
                if (first > 0 && first < list.Items.Count) list.TopItem = list.Items[first];
                drawing = false;
            }
            UpdateControls();
        }

        private void SelectRows(bool selected)
        {
            foreach (var v in rows.Values) v.Selected = selected && v.State != Step.Saved;
            Draw();
        }

        private void Stop()
        {
            if (active != null) active.Cancel();
            if (download != null) download.Cancel();
            Say("已请求停止，正在完成当前文件的处理。");
        }

        private async void Run(Func<CancellationToken, Task> task)
        {
            if (Busy) return;
            ResetPreview();
            active = new CancellationTokenSource();
            UpdateControls();
            try { await task(active.Token); }
            catch (OperationCanceledException) { Say("已停止。已保存的文件和临时区里的作品均保留。"); }
            catch (Exception error) { Say(error.Message); }
            finally
            {
                active.Dispose();
                active = null;
                Draw();
                if (closing) Close();
            }
        }

        private void SaveReport()
        {
            if (rows.Count == 0) return;
            try { FailureReport.Write(paths.Report, Sorted, account.Text, reverse.Checked); }
            catch (Exception error) { Say("无法写入清单，" + error.Message); }
        }

        private string LastReport
        {
            get { return File.Exists(paths.Report) ? paths.Report : Path.Combine(paths.Root, "legacy-report.html"); }
        }

        private void ShowReport()
        {
            if (rows.Count > 0) FailureReport.Write(paths.Report, Sorted, account.Text, reverse.Checked);
            OpenPath(LastReport);
        }

        private void Restore()
        {
            ResetPreview();
            owner = "";
            home = null;
            url.Clear();
            rows.Clear();
            account.Text = "临时区";
            foreach (var id in store.StagedIds())
            {
                var v = new Video(new Card { id = id, title = store.ReadTitle(id) });
                v.Set(Step.Staged);
                rows.Add(id, v);
            }
            Draw();
            Say("临时区共有 " + rows.Count + " 条作品。勾选后点击「保存到…」。");
        }

        private async Task Extract(CancellationToken token)
        {
            var batch = Sorted.Where(v => v.Selected && v.CanFetch).ToArray();
            int current = 0, succeeded = 0;
            try
            {
                foreach (var video in batch)
                {
                    token.ThrowIfCancellationRequested();
                    video.Set(Step.Extracting);
                    Draw();
                    Say(String.Format("正在核对并提取 {0} / {1}　{2}", ++current, batch.Length, video.Title));
                    try
                    {
                        await workers.Fetch(video, owner, token);
                        video.Title = store.ReadTitle(video.Id);
                        video.Set(Step.Staged);
                        succeeded++;
                    }
                    catch (OperationCanceledException) { video.Set(Step.Waiting); throw; }
                    catch (Exception error)
                    {
                        video.Set(Step.FetchFailed, error.Message);
                        // Do not send more requests after the service explicitly rate-limits this batch.
                        if (error.Message.Contains("HTTP 429"))
                        {
                            Say("网站暂时限制请求，批次已暂停。其余作品仍待提取，请稍后再试。");
                            return;
                        }
                    }
                }
                Say(String.Format("已提取 {0} / {1} 条。{2}", succeeded, batch.Length, succeeded < batch.Length
                    ? "悬停查看原因，双击作品可查看网页提供的下载选项。" : "点击「保存到…」选择目录。"));
            }
            finally { SaveReport(); }
        }

        private string ChooseFolder(string description)
        {
            using (var dialog = new FolderBrowserDialog { SelectedPath = paths.Folder, Description = description })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return null;
                paths.SetFolder(dialog.SelectedPath);
                location.Text = paths.Folder;
                return paths.Folder;
            }
        }

        private async Task Export(CancellationToken token)
        {
            var batch = Sorted.Where(v => v.Selected && v.Ready).ToArray();
            var output = ChooseFolder("保存 " + batch.Length + " 条视频，保留原视频标题");
            if (output == null) { Say("已取消保存，作品仍在临时区。"); return; }
            var files = new List<string>();
            int current = 0;
            try
            {
                foreach (var video in batch)
                {
                    token.ThrowIfCancellationRequested();
                    Say(String.Format("正在保存 {0} / {1}　{2}", ++current, batch.Length, video.Title));
                    try
                    {
                        string file = await Task.Run(() => store.Export(video.Id, output));
                        files.Add(file);
                        video.Set(Step.Saved);
                    }
                    catch (Exception error) { video.Set(Step.SaveFailed, error.Message); }
                    Draw();
                }
            }
            finally { SaveReport(); }
            string summary = String.Format("已保存或复用 {0} / {1} 条。", files.Count, batch.Length);
            Say(summary + (files.Count == batch.Length ? output : "请查看未保存清单，保存失败的作品可以重试。"));
            if (transcribe.Checked && files.Count > 0)
                await Transcribe(files.Distinct(StringComparer.OrdinalIgnoreCase).ToArray(), output, summary, token);
        }

        private void ConfigureSpeech()
        {
            using (var dialog = new Form {
                Text = "转写设置", Font = Font, ClientSize = new Size(536, 274), BackColor = Color.White,
                FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false,
                StartPosition = FormStartPosition.CenterParent
            })
            {
                CaptionLabel(dialog, "语音模型或本地模型目录", 22, 10, 490, 30, 14, true);
                var models = Place(dialog, new ComboBox(), 23, 44, 490, 30);
                models.Items.AddRange(new object[] { "tiny", "small", "medium", "large-v3" });
                string name = Path.GetFileName(paths.Model);
                models.Text = paths.Model == Path.Combine(paths.Project, "local", "models", name)
                    ? name : paths.Model;
                CaptionLabel(dialog, "专业词汇（可选，用逗号分隔）", 22, 78, 490, 30, 14, true);
                var words = Place(dialog, new TextBox { Text = paths.Prompt, MaxLength = 512 }, 23, 111, 490, 30);
                CaptionLabel(dialog, "仅使用已安装的本地模型。添加模型请运行项目中的\r\nscripts\\setup-transcription.ps1 -Model small", 22, 143, 490, 55, 13);
                var ok = ButtonFor(dialog, "保存设置", 387, 216, 126, () => {
                    try
                    {
                        paths.SetTranscription(models.Text.Trim(), words.Text.Trim());
                        dialog.DialogResult = DialogResult.OK;
                    }
                    catch (Exception error)
                    {
                        MessageBox.Show(dialog, error.Message, "转写设置", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    }
                }, true);
                dialog.AcceptButton = ok;
                if (dialog.ShowDialog(this) == DialogResult.OK) Say("转写设置已保存，下一次转写生效。");
            }
        }

        private async Task TranscribeLocal(CancellationToken token)
        {
            using (var dialog = new OpenFileDialog {
                Multiselect = true, Title = "选择需要提取口播的本地视频",
                Filter = "本地视频|*.mp4;*.mov;*.mkv;*.avi;*.webm;*.m4v|所有文件|*.*"
            })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                string output = ChooseFolder("选择转写结果的保存目录，视频原件保持不变");
                if (output != null) await Transcribe(dialog.FileNames, output, "", token);
            }
        }

        private async Task Transcribe(string[] files, string output, string summary, CancellationToken token)
        {
            var progress = new Progress<string>(line => { if (Busy) Say(line); });
            Say("正在启动本地转写…");
            try
            {
                await workers.Transcribe(files, output, progress, token);
                Say(summary + "已完成转写，结果位于 " + Path.Combine(output, "本地导入"));
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception error) { Say(summary + "转写未全部完成，" + error.Message); }
        }
    }
}
