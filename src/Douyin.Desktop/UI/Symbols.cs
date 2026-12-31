using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace Yingji
{
    internal enum Symbol
    {
        None, Gear, Wave, Link, Folder, FolderOpen, Clipboard, ArrowRight, Tray,
        Scan, Stop, Back, Download, Save, Report, Info, Film, Play, Check
    }

    internal static class Symbols
    {
        // A 20-unit grid keeps the optical weight consistent at different button sizes.
        public static void Draw(Graphics g, Symbol symbol, Color color, float x, float y, float size)
        {
            if (symbol == Symbol.None || size <= 0) return;
            var state = g.Save();
            try
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                g.TranslateTransform(x, y);
                g.ScaleTransform(size / 20f, size / 20f);
                using (var pen = new Pen(color, 1.7f) {
                    StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round
                })
                using (var brush = new SolidBrush(color))
                {
                    Paint(g, pen, brush, symbol);
                }
            }
            finally { g.Restore(state); }
        }

        private static void Paint(Graphics g, Pen p, Brush fill, Symbol symbol)
        {
            switch (symbol)
            {
                case Symbol.Gear:
                    var teeth = new PointF[32];
                    for (int i = 0; i < teeth.Length; ++i)
                    {
                        double angle = (Math.PI / 4) * (i / 4) + (i % 4 * 2 - 3) * Math.PI / 32;
                        double radius = i % 4 == 1 || i % 4 == 2 ? 8.6 : 6.8;
                        teeth[i] = new PointF(10 + (float)(Math.Cos(angle) * radius),
                            10 + (float)(Math.Sin(angle) * radius));
                    }
                    g.DrawPolygon(p, teeth);
                    g.DrawEllipse(p, 7, 7, 6, 6);
                    break;
                case Symbol.Wave:
                    p.Width = 2;
                    g.DrawLine(p, 2, 8, 2, 12);
                    g.DrawLine(p, 6, 4.5f, 6, 15.5f);
                    g.DrawLine(p, 10, 2, 10, 18);
                    g.DrawLine(p, 14, 6, 14, 14);
                    g.DrawLine(p, 18, 8.5f, 18, 11.5f);
                    break;
                case Symbol.Link:
                    g.TranslateTransform(10, 10);
                    g.RotateTransform(-45);
                    using (var half = new GraphicsPath())
                    {
                        half.AddArc(-6, -3.5f, 7, 7, 46, 44);
                        half.AddArc(-10, -3.5f, 7, 7, 90, 180);
                        half.AddArc(-6, -3.5f, 7, 7, 270, 44);
                        g.DrawPath(p, half);
                        g.RotateTransform(180);
                        g.DrawPath(p, half);
                    }
                    g.DrawLine(p, -4, 0, 4, 0);
                    break;
                case Symbol.Folder:
                case Symbol.FolderOpen:
                    using (var folder = new GraphicsPath())
                    {
                        folder.AddArc(1.5f, 13, 4, 4, 90, 90);
                        folder.AddArc(1.5f, 3.5f, 4, 4, 180, 90);
                        folder.AddLine(7.5f, 3.5f, 10, 6);
                        if (symbol == Symbol.Folder)
                        {
                            folder.AddArc(14.5f, 6, 4, 4, 270, 90);
                            folder.AddArc(14.5f, 13, 4, 4, 0, 90);
                            folder.CloseFigure();
                        }
                        else
                        {
                            folder.AddLine(10, 6, 16, 6);
                            folder.StartFigure();
                            folder.AddLine(2.5f, 16, 5, 9);
                            folder.AddLine(18.5f, 9, 16, 17);
                            folder.AddLine(16, 17, 3.5f, 17);
                        }
                        g.DrawPath(p, folder);
                    }
                    break;
                case Symbol.Clipboard:
                    using (var board = new GraphicsPath())
                    {
                        board.AddArc(3.5f, 4, 4, 4, 270, -90);
                        board.AddArc(3.5f, 14.5f, 4, 4, 180, -90);
                        board.AddArc(12.5f, 14.5f, 4, 4, 90, -90);
                        board.AddArc(12.5f, 4, 4, 4, 0, -90);
                        g.DrawPath(p, board);
                    }
                    RoundedRect(g, p, 7, 1.5f, 6, 4, 1.5f);
                    break;
                case Symbol.ArrowRight:
                    g.DrawLine(p, 2, 10, 17, 10);
                    Stroke(g, p, 11, 4, 17, 10, 11, 16);
                    break;
                case Symbol.Tray:
                    Stroke(g, p, 1.5f, 10, 4.5f, 3.5f, 15.5f, 3.5f, 18.5f, 10);
                    using (var tray = new GraphicsPath())
                    {
                        tray.AddLine(1.5f, 10, 6, 10);
                        tray.AddArc(6, 6.5f, 8, 7, 180, -180);
                        tray.AddLine(14, 10, 18.5f, 10);
                        tray.AddArc(14.5f, 12.5f, 4, 4, 0, 90);
                        tray.AddArc(1.5f, 12.5f, 4, 4, 90, 90);
                        tray.CloseFigure();
                        g.DrawPath(p, tray);
                    }
                    break;
                case Symbol.Scan:
                    for (int i = 0; i < 4; ++i)
                    {
                        using (var corner = new GraphicsPath())
                        {
                            corner.AddLine(2, 7, 2, 4.5f);
                            corner.AddArc(2, 2, 5, 5, 180, 90);
                            corner.AddLine(4.5f, 2, 7, 2);
                            g.DrawPath(p, corner);
                        }
                        g.TranslateTransform(20, 0);
                        g.RotateTransform(90);
                    }
                    g.DrawLine(p, 4, 10, 16, 10);
                    break;
                case Symbol.Stop:
                    g.DrawEllipse(p, 1.75f, 1.75f, 16.5f, 16.5f);
                    g.FillRectangle(fill, 7, 7, 6, 6);
                    break;
                case Symbol.Back:
                    p.Width = 2;
                    Stroke(g, p, 13, 3, 6, 10, 13, 17);
                    break;
                case Symbol.Download:
                case Symbol.Save:
                    g.DrawLine(p, 10, 2, 10, 12.5f);
                    Stroke(g, p, 5.5f, 8, 10, 12.5f, 14.5f, 8);
                    if (symbol == Symbol.Save)
                    {
                        using (var path = new GraphicsPath())
                        {
                            path.AddLine(2, 12, 2, 15.5f);
                            path.AddArc(2, 13, 5, 5, 180, -90);
                            path.AddArc(13, 13, 5, 5, 90, -90);
                            path.AddLine(18, 15.5f, 18, 12);
                            g.DrawPath(p, path);
                        }
                    }
                    else g.DrawLine(p, 3, 17.5f, 17, 17.5f);
                    break;
                case Symbol.Report:
                    RoundedRect(g, p, 3, 1.5f, 14, 17, 2.5f);
                    g.DrawLine(p, 6.5f, 6, 13.5f, 6);
                    g.DrawLine(p, 6.5f, 10, 13.5f, 10);
                    g.DrawLine(p, 6.5f, 14, 10.5f, 14);
                    break;
                case Symbol.Info:
                    g.DrawEllipse(p, 1.75f, 1.75f, 16.5f, 16.5f);
                    g.FillEllipse(fill, 8.9f, 4.8f, 2.2f, 2.2f);
                    Stroke(g, p, 8.8f, 9, 10, 9, 10, 14, 11.5f, 14);
                    break;
                case Symbol.Film:
                    RoundedRect(g, p, 1.5f, 3, 17, 14, 3);
                    g.FillPolygon(fill, new[] { new PointF(8, 6.5f), new PointF(13.5f, 10), new PointF(8, 13.5f) });
                    break;
                case Symbol.Play:
                    using (var play = new GraphicsPath())
                    {
                        play.AddBezier(4, 3.5f, 4, 2, 5, 1.5f, 6.4f, 2.3f);
                        play.AddLine(6.4f, 2.3f, 17, 8.6f);
                        play.AddBezier(17, 8.6f, 18.3f, 9.4f, 18.3f, 10.6f, 17, 11.4f);
                        play.AddLine(17, 11.4f, 6.4f, 17.7f);
                        play.AddBezier(6.4f, 17.7f, 5, 18.5f, 4, 18, 4, 16.5f);
                        play.CloseFigure();
                        g.FillPath(fill, play);
                    }
                    break;
                case Symbol.Check:
                    p.Width = 2.2f;
                    Stroke(g, p, 2.5f, 10, 7.5f, 15, 17.5f, 4.5f);
                    break;
            }
        }

        private static void Stroke(Graphics g, Pen pen, params float[] xy)
        {
            var points = new PointF[xy.Length / 2];
            for (int i = 0; i < points.Length; ++i)
                points[i] = new PointF(xy[i * 2], xy[i * 2 + 1]);
            g.DrawLines(pen, points);
        }

        private static void RoundedRect(Graphics g, Pen pen, float x, float y, float w, float h, float r)
        {
            using (var path = new GraphicsPath())
            {
                float d = 2 * r;
                path.AddArc(x, y, d, d, 180, 90);
                path.AddArc(x + w - d, y, d, d, 270, 90);
                path.AddArc(x + w - d, y + h - d, d, d, 0, 90);
                path.AddArc(x, y + h - d, d, d, 90, 90);
                path.CloseFigure();
                g.DrawPath(pen, path);
            }
        }
    }
}
