using System;
using System.Drawing;
using System.Windows.Forms;
using Microsoft.Web.WebView2.WinForms;

namespace Yingji
{
    internal sealed partial class MainWindow
    {
        private static readonly Color Ink = Color.FromArgb(32, 37, 45);
        private static readonly Color Gray = Color.FromArgb(92, 102, 115);
        private static readonly Color Canvas = Color.FromArgb(243, 245, 248);
        private const AnchorStyles Across = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top;
        private const AnchorStyles RightTop = AnchorStyles.Top | AnchorStyles.Right;
        private const AnchorStyles Fill = Across | AnchorStyles.Bottom;
        private readonly ListView list = new ListView();
        private readonly TextBox url = new TextBox();
        private readonly WebView2 web = new WebView2();
        private readonly CheckBox reverse = new CheckBox(), transcribe = new CheckBox();
        private Label status, counts, account, location, intro, empty;
        private Button open, scan, extract, save, stop, report, restore, homeButton, paste, local, settings, all, none;

        private static Font Face(int size, bool bold = false)
        {
            return new Font("Microsoft YaHei UI", size, bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel);
        }

        private static T Place<T>(Control parent, T item, int x, int y, int width, int height,
            AnchorStyles anchor = AnchorStyles.Top | AnchorStyles.Left) where T : Control
        {
            item.SetBounds(x, y, width, height);
            item.Anchor = anchor;
            parent.Controls.Add(item);
            return item;
        }

        private static Label CaptionLabel(Control parent, string text, int x, int y, int width, int height,
            int size = 14, bool bold = false, AnchorStyles anchor = AnchorStyles.Top | AnchorStyles.Left)
        {
            return Place(parent, new Label {
                Text = text, Font = Face(size, bold), ForeColor = bold ? Ink : Gray,
                AutoEllipsis = true, UseMnemonic = false, TextAlign = ContentAlignment.MiddleLeft
            }, x, y, width, height, anchor);
        }

        private Button ButtonFor(Control parent, string text, int x, int y, int width, Action action,
            bool primary = false, AnchorStyles anchor = AnchorStyles.Top | AnchorStyles.Left)
        {
            var button = new Button {
                Text = text, Font = Face(14, primary), FlatStyle = FlatStyle.Flat,
                ForeColor = primary ? Color.White : Ink, BackColor = primary ? Ink : Color.White,
                Cursor = Cursors.Hand
            };
            button.FlatAppearance.BorderColor = primary ? Ink : Color.FromArgb(214, 219, 225);
            button.EnabledChanged += (s, e) => {
                button.BackColor = !button.Enabled ? Canvas : primary ? Ink : Color.White;
                button.FlatAppearance.BorderColor = primary && button.Enabled ? Ink : Color.FromArgb(214, 219, 225);
            };
            button.Click += (s, e) => {
                try { action(); }
                catch (Exception error) { Say(error.Message); }
            };
            return Place(parent, button, x, y, width, 36, anchor);
        }

        private void BuildWindow()
        {
            SuspendLayout();
            Text = "映集 · 主页视频提取";
            Font = Face(14);
            BackColor = Canvas;
            AutoScaleMode = AutoScaleMode.None;
            StartPosition = FormStartPosition.CenterScreen;
            MinimumSize = new Size(1060, 680);
            ClientSize = new Size(1280, 790);
            var header = Place(this, new Panel { BackColor = Ink }, 0, 0, 1280, 60, Across);
            header.Paint += (s, args) => {
                int i = 0;
                foreach (int h in new[] { 8, 18, 28, 18, 8 })
                    args.Graphics.FillRectangle(Brushes.White, 23 + i++ * 7, (60 - h) / 2, 4, h);
            };
            CaptionLabel(header, "映集", 69, 0, 70, 60, 23, true).ForeColor = Color.White;
            CaptionLabel(header, "/    主页视频提取", 139, 0, 240, 60, 17).ForeColor = Color.Gainsboro;
            settings = ButtonFor(header, "转写设置", 1004, 12, 112, ConfigureSpeech, false, RightTop);
            local = ButtonFor(header, "转写本地视频", 1128, 12, 132, () => Run(TranscribeLocal), false, RightTop);
            var top = Place(this, new Panel { BackColor = Color.White }, 16, 74, 1248, 112, Across);
            CaptionLabel(top, "主页链接", 18, 13, 76, 37, 14, true);
            var frame = Place(top, new Panel { BackColor = Canvas }, 99, 13, 845, 37, Across);
            url.BorderStyle = BorderStyle.None;
            url.BackColor = Canvas;
            url.AccessibleName = "主页链接";
            Place(frame, url, 10, 8, 825, 22, Across);
            url.KeyDown += (s, e) => {
                if (e.KeyCode != Keys.Enter) return;
                e.SuppressKeyPress = true;
                open.PerformClick();
            };
            paste = ButtonFor(top, "粘贴链接", 958, 13, 107,
                () => { if (Clipboard.ContainsText()) url.Text = Clipboard.GetText().Trim(); }, false, RightTop);
            open = ButtonFor(top, "打开主页", 1076, 13, 154, OpenProfile, true, RightTop);
            CaptionLabel(top, "保存位置", 18, 60, 76, 37, 14, true);
            location = CaptionLabel(top, paths.Folder, 105, 60, 839, 37, 14, false, Across);
            restore = ButtonFor(top, "查看临时区", 958, 60, 107, Restore, false, RightTop);
            ButtonFor(top, "打开保存文件夹", 1076, 60, 154, () => OpenPath(paths.Folder), false, RightTop);

            var split = Place(this, new SplitContainer {
                BackColor = Canvas, FixedPanel = FixedPanel.Panel1, SplitterWidth = 12
            }, 16, 200, 1248, 538, Fill);
            split.SplitterDistance = 564;
            split.Panel1MinSize = 506;
            split.Panel2MinSize = 340;
            var left = split.Panel1;
            var right = split.Panel2;
            left.BackColor = right.BackColor = Color.White;
            CaptionLabel(left, "作品列表", 16, 10, 95, 40, 18, true);
            account = CaptionLabel(left, "", 112, 10, left.Width - 254, 40, 14, false, Across);
            scan = ButtonFor(left, "扫描作品", left.Width - 130, 12, 114, () => Run(Scan), true, RightTop);
            all = ButtonFor(left, "全选", 16, 59, 68, () => SelectRows(true));
            none = ButtonFor(left, "取消全选", 92, 59, 92, () => SelectRows(false));
            reverse.Text = "最新在前";
            Place(left, reverse, 199, 58, 111, 37);
            reverse.CheckedChanged += (s, e) => Draw();
            stop = ButtonFor(left, "停止任务", left.Width - 130, 59, 114, Stop, false, RightTop);

            list.View = View.Details;
            list.BorderStyle = BorderStyle.None;
            list.CheckBoxes = list.FullRowSelect = list.ShowItemToolTips = true;
            list.MultiSelect = false;
            list.HideSelection = false;
            list.HeaderStyle = ColumnHeaderStyle.Nonclickable;
            list.SmallImageList = new ImageList { ImageSize = new Size(1, 32) };
            list.Columns.Add("序号", 70);
            list.Columns.Add("视频标题", 200);
            list.Columns.Add("发布日期", 96);
            list.Columns.Add("状态", 98);
            Place(left, list, 14, 108, left.Width - 28, left.Height - 244, Fill);
            Action fit = () => list.Columns[1].Width = Math.Max(110, list.ClientSize.Width - 290);
            list.Resize += (s, e) => fit();
            fit();
            list.ItemChecked += (s, e) => {
                if (drawing) return;
                ((Video)e.Item.Tag).Selected = e.Item.Checked;
                UpdateControls();
            };
            list.DoubleClick += (s, e) => Preview();
            empty = CaptionLabel(left, "打开主页后，点击「扫描作品」", 28, 139, left.Width - 56, left.Height - 280,
                15, false, Fill);
            empty.TextAlign = ContentAlignment.MiddleCenter;
            empty.BringToFront();

            var bottom = Place(left, new Panel(), 0, left.Height - 134, left.Width, 134,
                AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right);
            counts = CaptionLabel(bottom, "", 16, 0, bottom.Width - 32, 32, 14, true, Across);
            extract = ButtonFor(bottom, "① 提取选中", 16, 36, 172, () => Run(Extract), true);
            save = ButtonFor(bottom, "② 保存到…", 198, 36, bottom.Width - 214, () => Run(Export), true, Across);
            report = ButtonFor(bottom, "未保存清单", 16, 84, 172, ShowReport);
            transcribe.Text = "保存后自动转写";
            Place(bottom, transcribe, 202, 85, bottom.Width - 218, 35, Across);

            CaptionLabel(right, "主页预览", 16, 10, 135, 40, 18, true);
            homeButton = ButtonFor(right, "返回主页", right.Width - 128, 12, 112,
                () => { ResetPreview(); web.Source = home; }, false, RightTop);
            Place(right, web, 0, 60, right.Width, right.Height - 60, Fill);
            web.Visible = false;
            intro = CaptionLabel(right,
                "01　粘贴抖音主页链接，打开并扫描作品\r\n\r\n" +
                "02　勾选作品，提取到临时区\r\n\r\n" +
                "03　选择保存目录，可同时转写口播和字幕",
                10, 60, right.Width - 20, right.Height - 70, 15, false, Fill);
            intro.TextAlign = ContentAlignment.MiddleCenter;
            intro.BringToFront();
            status = CaptionLabel(this, "", 18, 740, 1244, 48, 14, false,
                AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom);
            ActiveControl = url;
            ResumeLayout(true);
        }
    }
}
