using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Yingji
{
    internal abstract class FramedForm : Form
    {
        private readonly int radius;
        private readonly FrameLayer layer = new FrameLayer();
        private WindowFrame frame;
        private Size bodySize;
        private bool updating;

        protected FramedForm(int radius)
        {
            this.radius = radius;
            FormBorderStyle = FormBorderStyle.None;
        }

        internal IntPtr FrameHandle { get { return layer.Handle; } }
        internal Bitmap RenderFrame() { return frame.Render(Size); }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            SyncFrame();
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            if (layer.Handle != IntPtr.Zero) layer.DestroyHandle();
            base.OnHandleDestroyed(e);
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            SyncFrame();
        }

        protected override void WndProc(ref Message message)
        {
            const int wmWindowPosChanged = 0x47;
            base.WndProc(ref message);
            if (message.Msg == wmWindowPosChanged) SyncFrame();
        }

        private void SyncFrame()
        {
            // Assigning Region can itself cause window position notifications.
            if (updating || !IsHandleCreated || Disposing || IsDisposed) return;
            updating = true;
            try
            {
                if (WindowState != FormWindowState.Normal || !Visible)
                {
                    layer.Hide();
                    if (WindowState == FormWindowState.Maximized && Region != null)
                    {
                        bodySize = Size.Empty;
                        Region = null;
                    }
                    return;
                }
                if (frame == null) frame = new WindowFrame(radius, BackColor);
                if (bodySize != Size)
                {
                    bodySize = Size;
                    Region = frame.Body(bodySize);
                }
                layer.Follow(this);
            }
            finally { updating = false; }
        }

        // Only this owned popup uses per-pixel alpha. WinForms and WebView2
        // keep their normal HWNDs, input handling, and live rendering.
        private sealed class FrameLayer : NativeWindow
        {
            private const int Layered = 0x80000, ToolWindow = 0x80, NoActivate = 0x8000000, Transparent = 0x20;
            private const int NoSize = 1, NoZOrder = 4, NoFocus = 0x10, Show = 0x40;
            private Size painted;

            internal void Hide()
            {
                if (Handle != IntPtr.Zero) ShowWindow(Handle, 0);
            }

            internal void Follow(FramedForm owner)
            {
                if (Handle == IntPtr.Zero)
                {
                    CreateHandle(new CreateParams {
                        Parent = owner.Handle,
                        Style = unchecked((int)0x80000000), // WS_POPUP
                        ExStyle = Layered | ToolWindow | NoActivate | Transparent
                    });
                    painted = Size.Empty;
                }
                var position = new Point(owner.Left - WindowFrame.Padding, owner.Top - WindowFrame.Padding);
                if (painted != owner.Size)
                {
                    using (var bitmap = owner.RenderFrame())
                    {
                        if (!Upload(bitmap, position, (byte)Math.Round(255 * owner.Opacity)))
                        {
                            Hide();
                            painted = Size.Empty;
                            return;
                        }
                    }
                    painted = owner.Size;
                }
                SetWindowPos(Handle, IntPtr.Zero, position.X, position.Y, 0, 0, NoSize | NoZOrder | NoFocus | Show);
            }

            private bool Upload(Bitmap bitmap, Point destination, byte opacity)
            {
                var size = bitmap.Size;
                var origin = Point.Empty;
                var blend = new Blend { Alpha = opacity, Format = 1 }; // AC_SRC_ALPHA
                var dc = CreateCompatibleDC(IntPtr.Zero);
                if (dc == IntPtr.Zero) return false;
                IntPtr image = IntPtr.Zero, previous = IntPtr.Zero;
                try
                {
                    image = bitmap.GetHbitmap(Color.FromArgb(0));
                    previous = SelectObject(dc, image);
                    return previous != IntPtr.Zero && UpdateLayeredWindow(Handle, IntPtr.Zero,
                        ref destination, ref size, dc, ref origin, 0, ref blend, 2); // ULW_ALPHA
                }
                finally
                {
                    if (previous != IntPtr.Zero) SelectObject(dc, previous);
                    if (image != IntPtr.Zero) DeleteObject(image);
                    DeleteDC(dc);
                }
            }

            [StructLayout(LayoutKind.Sequential)]
            private struct Blend { public byte Operation, Flags, Alpha, Format; }

            [DllImport("user32.dll")]
            private static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr dst, ref Point pos, ref Size size,
                IntPtr src, ref Point origin, int key, ref Blend blend, int flags);
            [DllImport("user32.dll")]
            private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int w, int h, int flags);
            [DllImport("user32.dll")]
            private static extern bool ShowWindow(IntPtr hwnd, int show);
            [DllImport("gdi32.dll")]
            private static extern IntPtr CreateCompatibleDC(IntPtr dc);
            [DllImport("gdi32.dll")]
            private static extern bool DeleteDC(IntPtr dc);
            [DllImport("gdi32.dll")]
            private static extern IntPtr SelectObject(IntPtr dc, IntPtr bitmap);
            [DllImport("gdi32.dll")]
            private static extern bool DeleteObject(IntPtr bitmap);
        }
    }
}
