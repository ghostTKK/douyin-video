using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Yingji
{
    internal sealed partial class MainWindow
    {
        private const int HeaderHeight = 60;
        private const int WmNcCalcSize = 0x83, WmNcHitTest = 0x84, WmNcLeftDoubleClick = 0xA3;
        private const int WmNcPaint = 0x85, WmNcActivate = 0x86;
        private const int WmGetMinMaxInfo = 0x24, HtCaption = 2;
        private const int HtLeft = 10, HtRight = 11, HtTop = 12, HtTopLeft = 13, HtTopRight = 14;
        private const int HtBottom = 15, HtBottomLeft = 16, HtBottomRight = 17;
        private Button maximize;

        protected override void SetClientSizeCore(int width, int height)
        {
            // WM_NCCALCSIZE below removes the system sizing margins.
            if (!IsHandleCreated) base.SetClientSizeCore(width, height);
            else Size = new Size(width, height);
        }

        // Keep Windows' move, resize and taskbar behavior. The entire frame is client area.
        protected override CreateParams CreateParams
        {
            get
            {
                const int thickFrame = 0x40000, systemMenu = 0x80000, minBox = 0x20000, maxBox = 0x10000;
                var style = base.CreateParams;
                style.Style |= systemMenu | minBox | maxBox;
                // Only the HWND needs a sizing frame. Form uses CreateParams
                // again when converting restored client bounds to window bounds.
                if (!IsHandleCreated || !Visible) style.Style |= thickFrame;
                return style;
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MinMaxInfo
        {
            public Point Reserved, MaxSize, MaxPosition, MinTrack, MaxTrack;
        }

        private int HitTest(Point point)
        {
            if (WindowState == FormWindowState.Normal)
            {
                const int edge = 6, corner = 13;
                // The extreme corners are outside the window. Keep the visible
                // curved part draggable in both directions.
                if (point.X < corner || point.X >= ClientSize.Width - corner)
                {
                    if (point.Y < corner) return point.X < corner ? HtTopLeft : HtTopRight;
                    if (point.Y >= ClientSize.Height - corner) return point.X < corner ? HtBottomLeft : HtBottomRight;
                }
                bool left = point.X < edge, right = point.X >= ClientSize.Width - edge;
                if (point.Y < edge) return HtTop;
                if (point.Y >= ClientSize.Height - edge) return HtBottom;
                if (left) return HtLeft;
                if (right) return HtRight;
            }
            return point.Y < HeaderHeight ? HtCaption : 1;
        }

        protected override void WndProc(ref Message message)
        {
            switch (message.Msg)
            {
                case WmNcCalcSize:
                case WmNcPaint:
                    // WS_THICKFRAME enables resizing, but its border lies inside
                    // our client area. Only the custom frame may paint it.
                    message.Result = IntPtr.Zero;
                    return;
                case WmNcActivate:
                    // Let Windows change activation without repainting the border.
                    message.LParam = new IntPtr(-1);
                    break;
                case WmNcHitTest:
                    var packed = message.LParam.ToInt64();
                    var screenPosition = new Point((short)packed, (short)(packed >> 16));
                    message.Result = (IntPtr)HitTest(PointToClient(screenPosition));
                    return;
                case WmNcLeftDoubleClick:
                    if (message.WParam.ToInt32() == HtCaption)
                    {
                        ToggleMaximize();
                        return;
                    }
                    break;
                case WmGetMinMaxInfo:
                    base.WndProc(ref message);
                    var screen = Screen.FromHandle(message.HWnd);
                    var area = screen.WorkingArea;
                    var info = (MinMaxInfo)Marshal.PtrToStructure(message.LParam, typeof(MinMaxInfo));
                    info.MaxPosition = new Point(area.Left - screen.Bounds.Left, area.Top - screen.Bounds.Top);
                    info.MaxSize = new Point(area.Width, area.Height);
                    Marshal.StructureToPtr(info, message.LParam, false);
                    return;
            }
            base.WndProc(ref message);
        }

        private void ToggleMaximize()
        {
            WindowState = WindowState == FormWindowState.Maximized ? FormWindowState.Normal : FormWindowState.Maximized;
        }

        private sealed class Header : Panel
        {
            public Header()
            {
                DoubleBuffered = true;
                BackColor = Canvas;
            }

            protected override void WndProc(ref Message message)
            {
                // Let Windows handle dragging, snapping, and double-clicks on bare toolbar space.
                if (message.Msg == WmNcHitTest) { message.Result = (IntPtr)(-1); return; }
                base.WndProc(ref message);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                base.OnPaint(e);
                var g = e.Graphics;
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                var mark = new RectangleF(102, 15, 30, 30);
                Round(g, new RectangleF(102, 16.5f, 30, 30), 8, Color.FromArgb(32, Blue));
                using (var path = Corners(mark, 8))
                using (var brush = new System.Drawing.Drawing2D.LinearGradientBrush(mark,
                    Color.FromArgb(69, 167, 255), Color.FromArgb(0, 91, 231), 80f))
                    g.FillPath(brush, path);
                int i = 0;
                foreach (int h in new[] { 6, 13, 20, 13, 6 })
                    Round(g, new RectangleF(107.8f + i++ * 4, 30 - h / 2f, 2.4f, h), 1.2f, Color.White);

                const TextFormatFlags flags = TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding;
                using (var name = Face(19, true))
                    TextRenderer.DrawText(g, "映集", name, new Rectangle(142, 0, 52, Height), Ink, flags);
                using (var title = Face(14))
                    TextRenderer.DrawText(g, "主页视频提取", title, new Rectangle(204, 1, 200, Height), Gray, flags);
                using (var divider = new Pen(Color.FromArgb(209, 212, 219)))
                    g.DrawLine(divider, 192, 22, 192, Height - 22);
            }
        }

        private sealed class WindowLight : Button
        {
            private readonly Color tint;
            private bool held;
            public bool ShowMark;

            public WindowLight(string name, Color color)
            {
                Name = AccessibleName = name;
                tint = color;
                BackColor = Canvas;
                TabStop = false;
                FlatStyle = FlatStyle.Flat;
                FlatAppearance.BorderSize = 0;
                DoubleBuffered = true;
            }

            protected override void OnMouseDown(MouseEventArgs e) { held = true; Invalidate(); base.OnMouseDown(e); }
            protected override void OnMouseCaptureChanged(EventArgs e) { held = false; Invalidate(); base.OnMouseCaptureChanged(e); }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                g.Clear(Canvas);
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                float x = Width / 2f, y = Height / 2f;
                Round(g, new RectangleF(x - 6.6f, y - 6.6f, 13.2f, 13.2f), 7,
                    held ? ControlPaint.Dark(tint, .18f) : tint, Color.FromArgb(34, 0, 0, 0), .9f);
                if (!ShowMark && !SystemInformation.HighContrast) return;
                using (var pen = new Pen(Color.FromArgb(160, 44, 27, 14), 1.35f))
                {
                    if (Name == "关闭")
                    {
                        g.DrawLine(pen, x - 2.6f, y - 2.6f, x + 2.6f, y + 2.6f);
                        g.DrawLine(pen, x - 2.6f, y + 2.6f, x + 2.6f, y - 2.6f);
                    }
                    else if (Name == "最小化") g.DrawLine(pen, x - 3.5f, y, x + 3.5f, y);
                    else
                    {
                        float d = AccessibleName == "还原" ? -1 : 1;
                        using (var brush = new SolidBrush(Color.FromArgb(165, 5, 45, 20)))
                        {
                            foreach (int sign in new[] { -1, 1 })
                            {
                                float p = sign * (d > 0 ? 3.1f : .65f);
                                float q = p - sign * d * 4.3f;
                                g.FillPolygon(brush, new[] { new PointF(x + p, y + p),
                                    new PointF(x + q, y + p), new PointF(x + p, y + q) });
                            }
                        }
                    }
                }
            }
        }

        private void AddHeader()
        {
            var header = Place(this, new Header(), 0, 0, 1280, HeaderHeight, Across);
            var lights = new[] {
                new WindowLight("关闭", Color.FromArgb(255, 95, 87)),
                new WindowLight("最小化", Color.FromArgb(255, 189, 46)),
                new WindowLight("最大化", Color.FromArgb(40, 200, 64))
            };
            Action<bool> highlight = show => {
                foreach (var light in lights) { light.ShowMark = show; light.Invalidate(); }
            };
            for (int i = 0; i < lights.Length; i++)
            {
                var light = Place(header, lights[i], 14 + 22 * i, 15, 22, 30);
                light.MouseEnter += (s, e) => highlight(true);
                light.MouseLeave += (s, e) => highlight(false);
            }
            lights[0].Click += (s, e) => Close();
            lights[1].Click += (s, e) => WindowState = FormWindowState.Minimized;
            maximize = lights[2];
            maximize.Click += (s, e) => ToggleMaximize();
            settings = ButtonFor(header, "转写设置", 1003, 12, 112, ConfigureSpeech,
                Appearance.Quiet, Symbol.Gear, RightTop);
            local = ButtonFor(header, "转写本地视频", 1121, 12, 143, () => Run(TranscribeLocal),
                Appearance.Raised, Symbol.Wave, RightTop);
            Resize += (s, e) => {
                header.Invalidate();
                maximize.AccessibleName = WindowState == FormWindowState.Maximized ? "还原" : "最大化";
                maximize.Invalidate();
            };
        }
    }
}
