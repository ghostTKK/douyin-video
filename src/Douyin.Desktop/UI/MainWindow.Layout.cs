using System;
using System.Drawing;
using System.Windows.Forms;
using Microsoft.Web.WebView2.WinForms;

namespace Yingji
{
    internal sealed partial class MainWindow
    {
        private static readonly Color Ink = Color.FromArgb(30, 31, 36);
        private static readonly Color Gray = Color.FromArgb(104, 109, 121);
        private static readonly Color Canvas = Color.FromArgb(243, 244, 248);
        private const AnchorStyles Across = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top;
        private const AnchorStyles RightTop = AnchorStyles.Top | AnchorStyles.Right;
        private const AnchorStyles Fill = Across | AnchorStyles.Bottom;
        private readonly ListView list = new WorkList();
        private readonly TextBox url = new TextBox(), location = new TextBox();
        private readonly WebView2 web = new WebView2();
        private readonly CheckBox reverse = new Switch(), transcribe = new Switch();
        private Label status, account;
        private readonly Label[] counts = new Label[4];
        private Control intro, empty;
        private Button browse, openFolder;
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

        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        private static extern IntPtr SendMessage(IntPtr handle, int msg, IntPtr parameter, string text);

        private Button InputRow(Panel parent, TextBox field, string label, int y, Symbol symbol,
            string actionName, Action action)
        {
            CaptionLabel(parent, label, 52, y, 67, 40, 14, true);
            parent.Paint += (s, e) => Symbols.Draw(e.Graphics, symbol, Gray, 24, y + 10, 19);
            return Field(parent, field, label, 124, y, 937, actionName, action);
        }

        private Button Field(Control parent, TextBox field, string label, int x, int y, int width,
            string actionName = null, Action action = null)
        {
            var frame = Place(parent, new Panel { BackColor = FieldColor }, x, y, width, 40, Across);
            field.BorderStyle = BorderStyle.None;
            field.BackColor = FieldColor;
            field.ForeColor = Ink;
            field.AccessibleName = field.Name = label;
            field.Font = Face(14);
            Place(frame, field, 14, 10, frame.Width - (action == null ? 28 : 126), 22, Across);
            frame.Click += (s, e) => field.Focus();
            frame.Paint += (s, e) => {
                var g = e.Graphics;
                g.Clear(Color.White);
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                Round(g, new RectangleF(1.5f, 1.5f, frame.Width - 3, frame.Height - 3), 10, FieldColor,
                    field.Focused ? Color.FromArgb(144, 192, 255) : Color.FromArgb(234, 235, 240), field.Focused ? 2 : 1);
                if (action != null)
                    using (var pen = new Pen(Color.FromArgb(218, 221, 228)))
                        g.DrawLine(pen, frame.Width - 100, 12, frame.Width - 100, 28);
            };
            field.GotFocus += (s, e) => frame.Invalidate();
            field.LostFocus += (s, e) => frame.Invalidate();
            frame.Resize += (s, e) => frame.Invalidate();
            if (action == null) return null;
            return ButtonFor(frame, actionName, frame.Width - 97, 5, 91, action,
                Appearance.Inline, Symbol.None, RightTop, 30);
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
            AddHeader();
            var top = Place(this, new Surface(), 14, 60, 1252, 120, Across);
            paste = InputRow(top, url, "主页链接", 16, Symbol.Link, "粘贴链接",
                () => { if (Clipboard.ContainsText()) url.Text = Clipboard.GetText().Trim(); });
            url.HandleCreated += (s, e) => SendMessage(url.Handle, 0x1501, (IntPtr)1, "粘贴抖音账号主页链接或分享短链");
            url.KeyDown += (s, e) => {
                if (e.KeyCode != Keys.Enter) return;
                e.SuppressKeyPress = true;
                open.PerformClick();
            };
            open = ButtonFor(top, "打开主页", 1075, 16, 156, OpenProfile, Appearance.Filled, Symbol.ArrowRight, RightTop, 40);
            browse = InputRow(top, location, "保存位置", 62, Symbol.Folder, "选择目录", BrowseFolder);
            location.Text = paths.Folder;
            location.KeyDown += LocationKeyDown;
            location.Leave += (s, e) => RememberExistingFolder();
            openFolder = ButtonFor(top, "打开保存文件夹", 1075, 62, 156, () => OpenPath(ApplyFolder()),
                Appearance.Neutral, Symbol.FolderOpen, RightTop, 40);

            var split = Place(this, new SplitContainer {
                BackColor = Canvas, FixedPanel = FixedPanel.Panel1, SplitterWidth = 10
            }, 14, 190, 1252, 556, Fill);
            split.SplitterDistance = 560;
            split.Panel1MinSize = 500;
            split.Panel2MinSize = 358;
            var left = new Surface { Dock = DockStyle.Fill };
            var right = new Surface { Dock = DockStyle.Fill };
            split.Panel1.Controls.Add(left);
            split.Panel2.Controls.Add(right);
            split.Panel1.PerformLayout();
            split.Panel2.PerformLayout();
            BuildLibrary(left);
            BuildPreview(right);
            status = CaptionLabel(this, "", 43, 747, 1210, 36, 13, false,
                AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom);
            Paint += (s, e) => Symbols.Draw(e.Graphics, Symbol.Info, Gray, 20, status.Top + 10, 16);
            ResizeRedraw = true;
            ActiveControl = url;
            ResumeLayout(true);
        }

        private void BuildLibrary(Panel left)
        {
            CaptionLabel(left, "作品列表", 22, 13, 90, 38, 18, true);
            account = CaptionLabel(left, "", 112, 14, left.Width - 390, 38, 13, false, Across);
            restore = ButtonFor(left, "查看临时区", left.Width - 266, 14, 123, Restore,
                Appearance.Quiet, Symbol.Tray, RightTop, 36);
            scan = ButtonFor(left, "扫描作品", left.Width - 137, 14, 117, () => Run(Scan),
                Appearance.Tinted, Symbol.Scan, RightTop, 36);
            all = ButtonFor(left, "全选", 13, 58, 53, () => SelectRows(true), Appearance.Text, Symbol.None, AnchorStyles.Top | AnchorStyles.Left, 32);
            none = ButtonFor(left, "取消全选", 70, 58, 79, () => SelectRows(false), Appearance.Text, Symbol.None, AnchorStyles.Top | AnchorStyles.Left, 32);
            reverse.Text = "最新在前";
            Place(left, reverse, 168, 58, 109, 32);
            reverse.CheckedChanged += (s, e) => Draw();
            stop = ButtonFor(left, "停止任务", left.Width - 121, 58, 105, Stop, Appearance.Stop, Symbol.Stop, RightTop, 32);
            left.Paint += (s, e) => {
                using (var pen = new Pen(Hairline))
                {
                    e.Graphics.DrawLine(pen, 68, 68, 68, 80);
                    e.Graphics.DrawLine(pen, 22, 100, left.Width - 22, 100);
                }
            };

            list.View = View.Details;
            list.BorderStyle = BorderStyle.None;
            list.CheckBoxes = list.FullRowSelect = list.ShowItemToolTips = true;
            list.MultiSelect = false;
            list.HideSelection = false;
            list.HeaderStyle = ColumnHeaderStyle.Nonclickable;
            list.SmallImageList = new ImageList { ImageSize = new Size(1, 38) };
            list.Columns.Add("序号", 76);
            list.Columns.Add("视频标题", 200);
            list.Columns.Add("发布日期", 91);
            list.Columns.Add("状态", 94);
            Place(left, list, 16, 106, left.Width - 32, left.Height - 257, Fill);
            Action fit = () => list.Columns[1].Width = Math.Max(110, list.ClientSize.Width - 284);
            list.Resize += (s, e) => fit();
            fit();
            list.ItemChecked += (s, e) => {
                if (drawing) return;
                ((Video)e.Item.Tag).Selected = e.Item.Checked;
                UpdateControls();
            };
            list.DoubleClick += (s, e) => Preview();
            empty = Place(left, new Welcome(false), 18, 105, left.Width - 36, left.Height - 256, Fill);
            empty.BringToFront();

            var bottom = Place(left, new Panel { BackColor = Color.White }, 20, left.Height - 146, left.Width - 40, 132,
                AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right);
            for (int i = 0; i < counts.Length; ++i)
            {
                counts[i] = CaptionLabel(bottom, "", 0, 7, 90, 29, 13);
                counts[i].TextAlign = ContentAlignment.MiddleCenter;
            }
            bottom.Paint += (s, e) => {
                using (var pen = new Pen(Hairline))
                {
                    e.Graphics.DrawLine(pen, 0, 0, bottom.Width, 0);
                    for (int i = 1; i < 4; ++i)
                    {
                        int x = bottom.Width * i / 4;
                        e.Graphics.DrawLine(pen, x, 15, x, 28);
                    }
                }
            };
            extract = ButtonFor(bottom, "提取选中", 0, 41, 251, () => Run(Extract), Appearance.Filled, Symbol.Download,
                AnchorStyles.Top | AnchorStyles.Left, 43);
            save = ButtonFor(bottom, "保存视频", 264, 41, 256, () => Run(Export), Appearance.Filled, Symbol.Save,
                AnchorStyles.Top | AnchorStyles.Left, 43);
            report = ButtonFor(bottom, "未保存清单", 0, 93, 156, ShowReport, Appearance.Text, Symbol.Report,
                AnchorStyles.Top | AnchorStyles.Left, 32);
            transcribe.Text = "保存后自动转写";
            Place(bottom, transcribe, bottom.Width - 145, 93, 145, 32, RightTop);
            Action fitFooter = () => {
                for (int i = 0; i < 4; ++i)
                    counts[i].SetBounds(bottom.Width * i / 4 + 2, 7, bottom.Width / 4 - 4, 29);
                extract.Width = (bottom.Width - 8) / 2;
                save.Left = extract.Width + 8;
                save.Width = bottom.Width - save.Left;
                bottom.Invalidate();
            };
            bottom.Resize += (s, e) => fitFooter();
            fitFooter();
        }

        private void BuildPreview(Panel right)
        {
            CaptionLabel(right, "主页预览", 22, 13, 110, 38, 18, true);
            homeButton = ButtonFor(right, "返回主页", right.Width - 126, 14, 108,
                () => { ResetPreview(); web.Source = home; }, Appearance.Text, Symbol.Back, RightTop, 36);
            Place(right, web, 6, 61, right.Width - 12, right.Height - 78, Fill);
            web.Visible = false;
            intro = Place(right, new Welcome(true), 15, 61, right.Width - 30, right.Height - 79, Fill);
            intro.BringToFront();
        }
    }
}
