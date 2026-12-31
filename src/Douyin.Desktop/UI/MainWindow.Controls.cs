using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Yingji
{
    internal sealed partial class MainWindow
    {
        private static readonly Color Blue = Color.FromArgb(0, 112, 232);
        private static readonly Color SoftBlue = Color.FromArgb(232, 242, 255);
        private static readonly Color Hairline = Color.FromArgb(230, 232, 237);
        private static readonly Color FieldColor = Color.FromArgb(244, 245, 248);
        private static readonly Color Muted = Color.FromArgb(145, 149, 159);
        private const TextFormatFlags CenterText = TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter |
            TextFormatFlags.HorizontalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix |
            TextFormatFlags.NoPadding;

        private static GraphicsPath Corners(RectangleF bounds, float radius)
        {
            float d = Math.Min(Math.Min(bounds.Width, bounds.Height), radius * 2);
            var path = new GraphicsPath();
            path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
            path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
            path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
            path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        private static void Round(Graphics g, RectangleF box, float radius, Color fill, Color line = default(Color), float stroke = 1)
        {
            if (box.Width < 1 || box.Height < 1) return;
            using (var path = Corners(box, radius))
            {
                if (fill.A != 0) using (var brush = new SolidBrush(fill)) g.FillPath(brush, path);
                if (line.A != 0) using (var pen = new Pen(line, stroke)) g.DrawPath(pen, path);
            }
        }

        // Draw the shadow inside the control bounds. No child window is clipped
        // by a region, which keeps the WebView and the native text caret intact.
        private sealed class Surface : Panel
        {
            public Surface()
            {
                DoubleBuffered = true;
                ResizeRedraw = true;
                BackColor = Color.White;
            }

            protected override void OnPaintBackground(PaintEventArgs e)
            {
                var g = e.Graphics;
                g.Clear(Canvas);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                Round(g, new RectangleF(1, 3, Width - 2, Height - 4), 17, Color.FromArgb(8, 20, 34, 60));
                Round(g, new RectangleF(2, 2, Width - 4, Height - 5), 16, Color.FromArgb(9, 20, 34, 60));
                Round(g, new RectangleF(2.5f, 1.5f, Width - 5, Height - 5), 16, Color.White,
                    Color.FromArgb(20, 30, 35, 60));
            }
        }

        private enum Appearance { Filled, Tinted, Neutral, Text, Quiet, Stop, Inline, Raised }

        // A real Button retains mnemonics, keyboard activation, tab order and UI automation.
        private sealed class ActionButton : Button
        {
            private Appearance style;
            public Appearance Style
            {
                get { return style; }
                set { if (style != value) { style = value; Invalidate(); } }
            }
            private readonly Symbol icon;
            private bool hover, down, keyDown;
            public ActionButton(Appearance style, Symbol icon)
            {
                this.style = style;
                this.icon = icon;
                FlatStyle = FlatStyle.Flat;
                FlatAppearance.BorderSize = 0;
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                    ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
                Cursor = Cursors.Hand;
                UseMnemonic = false;
            }

            protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hover = true; Invalidate(); }
            protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = false; Invalidate(); }
            protected override void OnMouseDown(MouseEventArgs e) { down = e.Button == MouseButtons.Left; Invalidate(); base.OnMouseDown(e); }
            protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }
            protected override void OnMouseCaptureChanged(EventArgs e) { down = false; Invalidate(); base.OnMouseCaptureChanged(e); }
            protected override void OnKeyDown(KeyEventArgs e) { keyDown = e.KeyCode == Keys.Space; Invalidate(); base.OnKeyDown(e); }
            protected override void OnKeyUp(KeyEventArgs e) { keyDown = false; Invalidate(); base.OnKeyUp(e); }
            protected override void OnLostFocus(EventArgs e) { keyDown = false; Invalidate(); base.OnLostFocus(e); }
            protected override void OnEnabledChanged(EventArgs e)
            {
                if (!Enabled) hover = down = keyDown = false;
                base.OnEnabledChanged(e);
                Invalidate();
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Parent.BackColor);
                bool pressed = Enabled && (keyDown || (hover && down));
                bool active = Enabled && hover;
                bool filled = style == Appearance.Filled;
                bool text = style == Appearance.Text || style == Appearance.Quiet || style == Appearance.Stop || style == Appearance.Inline;
                var surface = new RectangleF(2, 2, Width - 4, Height - 4);
                var radius = Math.Min(11, (Height - 4) / 2f);
                Color foreground = Ink;
                Color background;
                if (!Enabled)
                {
                    foreground = Color.FromArgb(147, 151, 160);
                    background = text ? Color.Transparent : Color.FromArgb(243, 244, 247);
                }
                else if (filled)
                {
                    foreground = Color.White;
                    background = pressed ? Color.FromArgb(0, 88, 190) : active ? Color.FromArgb(0, 105, 230) : Color.FromArgb(0, 119, 244);
                }
                else if (style == Appearance.Raised)
                {
                    background = pressed ? Hairline : active ? FieldColor : Color.White;
                }
                else if (style == Appearance.Tinted)
                {
                    foreground = Blue;
                    background = pressed ? Color.FromArgb(192, 221, 255) : active ? Color.FromArgb(213, 233, 255) : SoftBlue;
                }
                else if (text)
                {
                    foreground = style == Appearance.Stop ? Color.FromArgb(206, 51, 48) :
                        style == Appearance.Quiet ? Ink : Blue;
                    background = pressed ? Color.FromArgb(28, foreground) : active ? Color.FromArgb(16, foreground) : Color.Transparent;
                }
                else background = pressed ? Color.FromArgb(216, 219, 225) : active ? Color.FromArgb(230, 232, 237) : Color.FromArgb(239, 240, 244);
                if (SystemInformation.HighContrast)
                {
                    foreground = !Enabled ? SystemColors.GrayText : filled ? SystemColors.HighlightText : SystemColors.ControlText;
                    background = filled && Enabled ? SystemColors.Highlight : SystemColors.Control;
                }
                if (filled && Enabled && !pressed)
                {
                    var shade = surface;
                    shade.Offset(0, 1);
                    Round(g, shade, radius, Color.FromArgb(42, 0, 77, 181));
                }
                if (pressed) surface.Inflate(-0.6f, -0.6f);
                bool raised = style == Appearance.Raised && Enabled;
                if (raised)
                {
                    var shadow = surface;
                    shadow.Offset(0, 1);
                    Round(g, shadow, radius, Color.FromArgb(19, Ink));
                }
                Round(g, surface, radius, background, raised ? Color.FromArgb(21, Ink) : Color.Transparent);
                if (Focused && ShowFocusCues)
                    Round(g, new RectangleF(1, 1, Width - 2, Height - 2), radius + 1,
                        Color.Transparent, Color.FromArgb(165, Blue), 1.75f);

                int side = icon == Symbol.None ? 0 : Height >= 34 ? 17 : 15;
                int offset = side > 0 ? side + 6 : 0;
                int room = Width - 12 - offset;
                int width = Math.Min(room, TextRenderer.MeasureText(g, Text, Font, new Size(2048, Height),
                    TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding).Width + 2);
                int x = (Width - offset - width) / 2;
                int y = pressed ? 1 : 0;
                bool trailing = icon == Symbol.ArrowRight;
                if (side > 0) Symbols.Draw(g, icon, foreground, trailing ? x + width + 6 : x, (Height - side) / 2f + y, side);
                TextRenderer.DrawText(g, Text, Font, new Rectangle(x + (trailing ? 0 : offset) - 1, y, width + 2, Height), foreground, CenterText);
            }
        }

        private Button ButtonFor(Control parent, string text, int x, int y, int width, Action action,
            Appearance style = Appearance.Neutral, Symbol icon = Symbol.None,
            AnchorStyles anchor = AnchorStyles.Left | AnchorStyles.Top, int height = 36)
        {
            var button = new ActionButton(style, icon) {
                Text = text, Font = Face(height <= 32 ? 13 : 14, style == Appearance.Filled)
            };
            button.Click += (s, e) => {
                try { action(); }
                catch (Exception error) { Say(error.Message); }
            };
            return Place(parent, button, x, y, width, height, anchor);
        }

        private sealed class Switch : CheckBox
        {
            private readonly Timer timer = new Timer { Interval = 15 };
            private float position;
            private bool hover;
            public Switch()
            {
                AutoSize = false;
                Cursor = Cursors.Hand;
                Font = Face(13);
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                    ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
                timer.Tick += (s, e) => {
                    float target = Checked ? 1 : 0;
                    position += (target - position) * .42f;
                    if (Math.Abs(target - position) < .025f) { position = target; timer.Stop(); }
                    Invalidate();
                };
            }
            protected override void Dispose(bool disposing)
            {
                if (disposing) timer.Dispose();
                base.Dispose(disposing);
            }
            protected override void OnCheckedChanged(EventArgs e)
            {
                if (Visible && SystemInformation.IsMenuAnimationEnabled && !SystemInformation.HighContrast) timer.Start();
                else position = Checked ? 1 : 0;
                Invalidate();
                base.OnCheckedChanged(e);
            }
            protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
            protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                g.Clear(Parent.BackColor);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                float y = (Height - 18) / 2f;
                Color rail = Checked ? Blue : Color.FromArgb(201, 204, 212);
                if (SystemInformation.HighContrast) rail = Checked ? SystemColors.Highlight : SystemColors.GrayText;
                if (!Enabled) rail = Color.FromArgb(135, rail);
                else if (hover) rail = ControlPaint.Dark(rail, .08f);
                Round(g, new RectangleF(3, y, 31, 18), 9, rail);
                float x = 4.5f + 13 * position;
                Round(g, new RectangleF(x, y + 2.1f, 15, 15), 7.5f, Color.FromArgb(44, Color.Black));
                Round(g, new RectangleF(x, y + 1.35f, 15, 15), 7.5f, Color.White);
                if (Focused && ShowFocusCues)
                    Round(g, new RectangleF(1, y - 2, 35, 22), 11, Color.Transparent, Color.FromArgb(130, Blue), 1.5f);
                TextRenderer.DrawText(g, Text, Font, new Rectangle(42, 0, Width - 42, Height),
                    Enabled ? Ink : Muted, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            }
        }
    }
}
