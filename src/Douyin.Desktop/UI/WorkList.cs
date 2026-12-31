using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Yingji
{
    internal sealed class WorkList : ListView
    {
        private static readonly Color Ink = Color.FromArgb(34, 37, 43);
        private static readonly Color Secondary = Color.FromArgb(99, 105, 118);
        private static readonly Color Blue = Color.FromArgb(0, 119, 244);
        private static readonly Color PaleBlue = Color.FromArgb(232, 242, 255);
        private static readonly Color Header = Color.FromArgb(245, 246, 249);
        private readonly Font detail = new Font("Microsoft YaHei UI", 13, GraphicsUnit.Pixel);
        private readonly Font compact = new Font("Microsoft YaHei UI", 12, GraphicsUnit.Pixel);
        private const TextFormatFlags Flags = TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter |
            TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis |
            TextFormatFlags.PreserveGraphicsClipping;

        public WorkList()
        {
            OwnerDraw = true;
            DoubleBuffered = true;
            ResizeRedraw = true;
            BackColor = Color.White;
            ForeColor = Ink;
            AccessibleName = "作品列表";
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                detail.Dispose();
                compact.Dispose();
            }
            base.Dispose(disposing);
        }

        private static void CellText(Graphics g, Rectangle cell, int column, string value, Font font, Color color)
        {
            int offset = column == 0 ? 25 : 6;
            if (cell.Width <= offset + 4) return;
            var area = new Rectangle(cell.Left + offset, cell.Top, cell.Width - offset - 4, cell.Height);
            TextRenderer.DrawText(g, value, font, area, color, Flags |
                (column >= 2 ? TextFormatFlags.HorizontalCenter : TextFormatFlags.Left));
        }

        protected override void OnDrawColumnHeader(DrawListViewColumnHeaderEventArgs e)
        {
            if (SystemInformation.HighContrast) { e.DrawDefault = true; return; }
            using (var brush = new SolidBrush(Header)) e.Graphics.FillRectangle(brush, e.Bounds);
            CellText(e.Graphics, e.Bounds, e.ColumnIndex, e.Header.Text, compact, Secondary);
        }

        // In Details view a mouse move may trigger DrawItem without DrawSubItem.
        // Keep all painting inside the per-cell pass so hover cannot erase a row.
        protected override void OnDrawItem(DrawListViewItemEventArgs e)
        {
            e.DrawDefault = SystemInformation.HighContrast || View != View.Details;
        }

        protected override void OnDrawSubItem(DrawListViewSubItemEventArgs e)
        {
            if (SystemInformation.HighContrast) { e.DrawDefault = true; return; }
            var video = e.Item.Tag as Video;
            var g = e.Graphics;
            var cell = e.Bounds;
            bool failed = video != null && video.Failed;
            var surface = e.Item.Selected ? PaleBlue : failed ? Color.FromArgb(255, 245, 244) :
                e.ItemIndex % 2 == 0 ? Color.White : Color.FromArgb(249, 250, 252);
            using (var brush = new SolidBrush(surface)) g.FillRectangle(brush, cell);

            if (e.ColumnIndex == 0 && CheckBoxes && cell.Width >= 18)
                DrawCheck(g, cell, e.Item.Checked);
            if (e.ColumnIndex == 3 && video != null)
                DrawStatus(g, cell, video);
            else
                CellText(g, cell, e.ColumnIndex, e.SubItem.Text, detail,
                    e.ColumnIndex == 1 ? Ink : Secondary);
        }

        private void DrawCheck(Graphics g, Rectangle cell, bool selected)
        {
            // The native state image still handles mouse and keyboard input.
            var box = new RectangleF(cell.Left + 4, cell.Top + (cell.Height - 13) / 2f, 13, 13);
            var accent = Enabled ? Blue : Color.FromArgb(118, 167, 217);
            Rounded(g, box, 4, selected ? accent : Color.White, selected ? accent : Color.FromArgb(177, 183, 192));
            if (selected) Symbols.Draw(g, Symbol.Check, Color.White, box.X + .5f, box.Y + .5f, 12);
        }

        private void DrawStatus(Graphics g, Rectangle cell, Video video)
        {
            Color text = Secondary, background = Color.FromArgb(237, 239, 243);
            if (video.Failed)
            {
                text = Color.FromArgb(178, 49, 44);
                background = Color.FromArgb(255, 228, 225);
            }
            else if (video.State == Step.Saved || video.State == Step.Staged)
            {
                text = Color.FromArgb(21, 120, 72);
                background = Color.FromArgb(224, 247, 234);
            }
            else if (video.State == Step.Extracting)
            {
                text = Color.FromArgb(0, 93, 190);
                background = Color.FromArgb(216, 235, 255);
            }
            int width = Math.Min(cell.Width - 6, video.Status.Length * 12 + 18);
            if (width < 16) return;
            var badge = new Rectangle(cell.Left + (cell.Width - width) / 2 + 1,
                cell.Top + (cell.Height - 22) / 2, width, 22);
            Rounded(g, badge, 11, background, Color.Transparent);
            TextRenderer.DrawText(g, video.Status, compact, badge, text, Flags | TextFormatFlags.HorizontalCenter);
        }

        private static void Rounded(Graphics g, RectangleF box, float radius, Color fill, Color border)
        {
            var previous = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var path = new GraphicsPath())
            using (var brush = new SolidBrush(fill))
            {
                float d = Math.Min(box.Width, 2 * radius);
                path.AddArc(box.Left, box.Top, d, d, 180, 90);
                path.AddArc(box.Right - d, box.Top, d, d, 270, 90);
                path.AddArc(box.Right - d, box.Bottom - d, d, d, 0, 90);
                path.AddArc(box.Left, box.Bottom - d, d, d, 90, 90);
                path.CloseFigure();
                g.FillPath(brush, path);
                if (border.A != 0) using (var pen = new Pen(border)) g.DrawPath(pen, path);
            }
            g.SmoothingMode = previous;
        }
    }
}
