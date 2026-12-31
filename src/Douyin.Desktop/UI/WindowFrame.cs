using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace Yingji
{
    // The real window only occupies fully covered pixels. A transparent,
    // click-through layer paints the fractional edge and the shadow together.
    internal sealed class WindowFrame
    {
        internal const int Padding = 56;
        private const int SoftRadius = 14, SoftOffset = 10;
        private readonly int radius, slice;
        private readonly Color surface;
        private int[] tile;

        internal WindowFrame(int radius, Color surface)
        {
            this.radius = radius;
            this.surface = surface;
            // The straight stretchable strip must be clear of both corners' blur.
            slice = Padding + radius + 3 * SoftRadius + SoftOffset;
        }

        // A superellipse meets the straight sides with zero curvature.
        private static double Inset(int r, double y)
        {
            const double power = 2.4;
            return r * (1 - Math.Pow(1 - Math.Pow(1 - y / r, power), 1 / power));
        }

        internal Region Body(Size size)
        {
            using (var path = new GraphicsPath(FillMode.Winding))
            {
                path.AddRectangle(new Rectangle(0, radius, size.Width, size.Height - 2 * radius));
                for (int y = 0; y < radius; ++y)
                {
                    int x = (int)Math.Ceiling(Inset(radius, y));
                    int width = size.Width - 2 * x;
                    path.AddRectangle(new Rectangle(x, y, width, 1));
                    path.AddRectangle(new Rectangle(x, size.Height - 1 - y, width, 1));
                }
                return new Region(path);
            }
        }

        // Integrate horizontal pixel coverage across thin subpixel rows. Only
        // one corner needs sampling, regardless of the actual window dimensions.
        private static float[,] Corner(int r)
        {
            const int samples = 64;
            var result = new float[r, r];
            for (int y = 0; y < r; y++)
                for (int s = 0; s < samples; s++)
                {
                    double edge = Inset(r, y + (s + .5) / samples);
                    for (int x = (int)edge; x < r; x++)
                        result[x, y] += (float)Math.Min(1, x + 1 - edge) / samples;
                }
            return result;
        }

        private static float Coverage(float[,] corner, int x, int y)
        {
            if (x < 0 || y < 0) return 0;
            int r = corner.GetLength(0);
            return x < r && y < r ? corner[x, y] : 1;
        }

        // Three separable box passes approximate a Gaussian. Transposing on
        // output lets both directions share the same sliding sum.
        private static void BlurRows(float[] source, float[] target, int n, int radius)
        {
            for (int y = 0; y < n; y++)
            {
                int row = y * n;
                double sum = 0;
                for (int x = -radius; x < n; x++)
                {
                    if (x + radius < n) sum += source[row + x + radius];
                    if (x > radius) sum -= source[row + x - radius - 1];
                    if (x >= 0) target[x * n + y] = (float)(sum / (2 * radius + 1));
                }
            }
        }

        private static float[] Blur(float[] mask, int n, int radius)
        {
            var result = new float[mask.Length];
            var buffer = new float[mask.Length];
            for (int pass = 0; pass < 3; pass++)
            {
                BlurRows(pass == 0 ? mask : result, buffer, n, radius);
                BlurRows(buffer, result, n, radius);
            }
            return result;
        }

        private int[] MakeTile()
        {
            int n = 2 * slice + 1;
            var outer = Corner(radius);
            var inner = Corner(radius - 1);
            var mask = new float[n * n];
            for (int i = 0; i < mask.Length; ++i)
            {
                int x = slice - Math.Abs(i % n - slice) - Padding;
                int y = slice - Math.Abs(i / n - slice) - Padding;
                mask[i] = Coverage(outer, x, y);
            }
            var ambient = Blur(mask, n, SoftRadius);
            var contact = Blur(mask, n, 3);
            var pixels = new int[mask.Length];
            for (int i = 0; i < mask.Length; ++i)
            {
                int x = slice - Math.Abs(i % n - slice) - Padding;
                int y = slice - Math.Abs(i / n - slice) - Padding;
                float inside = Coverage(inner, x - 1, y - 1);
                if (inside == 1) continue; // Keep the live controls unobstructed.

                double shadow = .24 * ambient[Math.Max(0, i - SoftOffset * n)]
                              + .12 * contact[Math.Max(0, i - 2 * n)];
                double alpha = mask[i] + (1 - mask[i]) * shadow;
                double fill = mask[i] - .16 * (mask[i] - inside);
                double shade = alpha - fill;
                // UpdateLayeredWindow expects premultiplied BGRA.
                int a = (int)Math.Round(255 * alpha);
                int r = (int)Math.Round(surface.R * fill + 12 * shade);
                int g = (int)Math.Round(surface.G * fill + 15 * shade);
                int b = (int)Math.Round(surface.B * fill + 20 * shade);
                pixels[i] = a << 24 | r << 16 | g << 8 | b;
            }
            return pixels;
        }

        internal Bitmap Render(Size size)
        {
            if (tile == null) tile = MakeTile();
            int w = size.Width + 2 * Padding, h = size.Height + 2 * Padding;
            var image = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
            var data = image.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, image.PixelFormat);
            try
            {
                // Copy the four corners at 1:1. Only stretch constant-color
                // strips, never interpolate or resample the antialiased pixels.
                var row = new int[w];
                for (int y = 0; y < h; ++y)
                {
                    if (y <= slice || y >= h - slice)
                    {
                        int offset = (y <= slice ? y : 2 * slice + 1 - (h - y)) * (2 * slice + 1);
                        Array.Copy(tile, offset, row, 0, slice);
                        for (int x = slice; x < w - slice; x++) row[x] = tile[offset + slice];
                        Array.Copy(tile, offset + slice + 1, row, w - slice, slice);
                    }
                    Marshal.Copy(row, 0, data.Scan0 + y * data.Stride, w);
                }
            }
            finally { image.UnlockBits(data); }
            return image;
        }
    }
}
