using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Yingji
{
    internal sealed partial class MainWindow
    {
        // Keep both placeholders responsive to the split view and the compact window.
        private sealed class Welcome : Control
        {
            private readonly bool preview;
            public Welcome(bool preview)
            {
                this.preview = preview;
                DoubleBuffered = ResizeRedraw = true;
                BackColor = Color.White;
                TabStop = false;
                AccessibleName = preview ? "打开主页后在这里预览" : "扫描后的作品会显示在这里";
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                int middle = Width / 2;
                int top = (Height - (preview ? 178 : 119)) / 2 - (preview ? 15 : 0);
                var state = g.Save();
                g.TranslateTransform(middle, top);
                if (preview) DrawMovie(g);
                else DrawTray(g);
                g.Restore(state);

                int y = top + (preview ? 118 : 65);
                using (var title = Face(preview ? 19 : 16, true))
                using (var body = Face(14))
                {
                    TextRenderer.DrawText(g, preview ? "从一个主页开始" : "暂无作品", title,
                        new Rectangle(0, y, Width, 28), Ink, CenterText);
                    TextRenderer.DrawText(g, preview ? "在上方粘贴抖音主页链接，点击「打开主页」" : "打开主页后，点击「扫描作品」",
                        body, new Rectangle(0, y + 31, Width, 22), Gray, CenterText);
                }
            }

            private static void DrawTray(Graphics g)
            {
                Round(g, new RectangleF(-19, 3, 38, 32), 6, Color.FromArgb(232, 236, 243));
                Round(g, new RectangleF(-23, 10, 46, 30), 6, Color.FromArgb(210, 217, 228));
                Round(g, new RectangleF(-26, 17, 52, 24), 6, Color.FromArgb(248, 249, 252), Color.FromArgb(191, 202, 217));
                using (var shell = new GraphicsPath())
                {
                    shell.AddLine(-30, 31, -14, 31);
                    shell.AddBezier(-14, 31, -9, 31, -12, 39, -5, 39);
                    shell.AddLine(-5, 39, 5, 39);
                    shell.AddBezier(5, 39, 12, 39, 9, 31, 14, 31);
                    shell.AddLine(14, 31, 30, 31);
                    shell.AddArc(23, 31, 10, 10, 270, 90);
                    shell.AddArc(19, 41, 14, 14, 0, 90);
                    shell.AddArc(-33, 41, 14, 14, 90, 90);
                    shell.AddArc(-33, 31, 10, 10, 180, 90);
                    shell.CloseFigure();
                    using (var fill = new LinearGradientBrush(new Rectangle(0, 29, 2, 28),
                        Color.FromArgb(203, 213, 227), Color.FromArgb(159, 174, 197), 90f))
                        g.FillPath(fill, shell);
                }
            }

            private static void DrawMovie(Graphics g)
            {
                var state = g.Save();
                g.TranslateTransform(0, 51);
                for (int i = 0; i < 2; i++)
                {
                    var layer = g.Save();
                    g.RotateTransform(i == 0 ? -12 : 10);
                    Round(g, new RectangleF(-62, -37, 124, 78), 14,
                        i == 0 ? Color.FromArgb(200, 222, 255) : Color.FromArgb(219, 230, 253));
                    g.Restore(layer);
                }
                for (int i = 6; i > 0; --i)
                    Round(g, new RectangleF(-57 - i, -30 - i, 114 + 2 * i, 74 + 2 * i), 14 + i, Color.FromArgb(5, 0, 64, 178));
                var bounds = new RectangleF(-59, -37, 118, 77);
                using (var shape = Corners(bounds, 14))
                using (var paint = new LinearGradientBrush(bounds, Color.FromArgb(95, 181, 255),
                    Color.FromArgb(11, 97, 232), 58f))
                    g.FillPath(paint, shape);
                Round(g, new RectangleF(-58.5f, -36.5f, 117, 76), 13.5f, Color.Transparent, Color.FromArgb(88, Color.White));
                Round(g, new RectangleF(-19, -15.5f, 38, 38), 19, Color.FromArgb(32, 0, 53, 139));
                Round(g, new RectangleF(-19, -17.5f, 38, 38), 19, Color.FromArgb(249, Color.White));
                Symbols.Draw(g, Symbol.Play, Color.FromArgb(36, 128, 241), -9, -9, 21);
                g.Restore(state);
            }
        }
    }
}
