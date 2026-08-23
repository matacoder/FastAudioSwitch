using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Runtime.InteropServices;

namespace FastAudioSwitch
{
    // Everything is drawn at run time, so the .exe carries no bitmap resources
    // and the tray badge follows whatever name and colour the user chose.
    internal static class IconFactory
    {
        private const int Canvas = 64;   // draw large, downscale to the target
        private static readonly Dictionary<string, Icon> Cache = new Dictionary<string, Icon>(StringComparer.Ordinal);

        [DllImport("user32.dll")]
        private static extern int GetSystemMetrics(int index);

        // SM_CXSMICON, already DPI-scaled for a DPI-aware process.
        public static int TrayIconSize
        {
            get
            {
                try
                {
                    int size = GetSystemMetrics(49);
                    return size >= 8 && size <= 128 ? size : 16;
                }
                catch (Exception)
                {
                    return 16;
                }
            }
        }

        public static Icon Badge(string badge, Color color, int size)
        {
            string key = size + "|" + Config.FormatColor(color) + "|" + (badge ?? string.Empty);
            Icon cached;
            if (Cache.TryGetValue(key, out cached))
                return cached;

            using (Bitmap large = DrawBadge(badge, color))
            using (Bitmap scaled = Resize(large, size))
            {
                Icon icon = ToIcon(scaled);
                Cache[key] = icon;
                return icon;
            }
        }

        public static Bitmap BadgeBitmap(string badge, Color color, int size)
        {
            using (Bitmap large = DrawBadge(badge, color))
                return Resize(large, size);
        }

        private static Bitmap DrawBadge(string badge, Color color)
        {
            var bitmap = new Bitmap(Canvas, Canvas, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(bitmap))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.Clear(Color.Transparent);

                var bounds = new Rectangle(2, 2, Canvas - 5, Canvas - 5);
                using (GraphicsPath path = RoundedRect(bounds, 17))
                using (var fill = new LinearGradientBrush(bounds, Lighten(color, 0.18f), Darken(color, 0.12f), 65f))
                {
                    g.FillPath(fill, path);
                }

                string text = Shorten(badge);
                if (text.Length == 0)
                    return bitmap;

                using (var brush = new SolidBrush(Color.White))
                using (var format = new StringFormat(StringFormatFlags.NoWrap))
                {
                    format.Alignment = StringAlignment.Center;
                    format.LineAlignment = StringAlignment.Center;

                    float emSize = text.Length >= 2 ? 33f : 44f;
                    Font font = null;
                    try
                    {
                        // Shrink until it fits, so wide glyph pairs stay inside.
                        while (emSize > 10f)
                        {
                            font = new Font("Segoe UI", emSize, FontStyle.Bold, GraphicsUnit.Pixel);
                            SizeF measured = g.MeasureString(text, font, Canvas, format);
                            if (measured.Width <= Canvas - 14)
                                break;
                            font.Dispose();
                            font = null;
                            emSize -= 2f;
                        }
                        if (font == null)
                            font = new Font("Segoe UI", 10f, FontStyle.Bold, GraphicsUnit.Pixel);

                        g.DrawString(text, font, brush, new RectangleF(2, 1, Canvas - 4, Canvas - 4), format);
                    }
                    finally
                    {
                        if (font != null)
                            font.Dispose();
                    }
                }
            }
            return bitmap;
        }

        // The application icon: a speaker with two sound waves. Drawn as vectors
        // at the requested size so even a 256px shell preview stays sharp.
        public static Bitmap AppBitmap(int size)
        {
            var bitmap = new Bitmap(size, size, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(bitmap))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);
                g.ScaleTransform(size / (float)Canvas, size / (float)Canvas);

                var bounds = new Rectangle(2, 2, Canvas - 5, Canvas - 5);
                using (GraphicsPath path = RoundedRect(bounds, 17))
                using (var fill = new LinearGradientBrush(bounds,
                           Color.FromArgb(0x4C, 0x8D, 0xFF), Color.FromArgb(0x1D, 0x4E, 0xD8), 65f))
                {
                    g.FillPath(fill, path);
                }

                using (var white = new SolidBrush(Color.White))
                {
                    g.FillRectangle(white, 15, 27, 9, 11);
                    g.FillPolygon(white, new[]
                    {
                        new Point(23, 27), new Point(35, 16),
                        new Point(35, 49), new Point(23, 38)
                    });
                }

                using (var pen = new Pen(Color.White, 4f))
                {
                    pen.StartCap = LineCap.Round;
                    pen.EndCap = LineCap.Round;
                    g.DrawArc(pen, 29, 20, 22, 25, -55, 110);
                    g.DrawArc(pen, 29, 12, 34, 41, -50, 100);
                }
            }
            return bitmap;
        }

        public static Icon AppIcon(int size)
        {
            using (Bitmap bitmap = AppBitmap(size))
                return ToIcon(bitmap);
        }

        // Two letters at most: "HDMI" stays "HD", "Realtek Output" becomes "RO".
        public static string Shorten(string text)
        {
            if (string.IsNullOrEmpty(text))
                return string.Empty;

            text = text.Trim();
            if (text.Length <= 2)
                return text.ToUpperInvariant();

            string[] words = text.Split(new[] { ' ', '-', '_', '(', ')', '.', '/' },
                StringSplitOptions.RemoveEmptyEntries);
            if (words.Length >= 2)
                return (char.ToUpperInvariant(words[0][0]).ToString() + char.ToUpperInvariant(words[1][0])).Trim();

            return text.Substring(0, 2).ToUpperInvariant();
        }

        private static Bitmap Resize(Bitmap source, int size)
        {
            var target = new Bitmap(size, size, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(target))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.CompositingQuality = CompositingQuality.HighQuality;
                g.Clear(Color.Transparent);
                g.DrawImage(source, new Rectangle(0, 0, size, size));
            }
            return target;
        }

        private static GraphicsPath RoundedRect(Rectangle bounds, int radius)
        {
            int d = radius * 2;
            var path = new GraphicsPath();
            path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
            path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
            path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
            path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        public static Color Lighten(Color color, float amount)
        {
            return Color.FromArgb(color.A,
                (int)Math.Min(255, color.R + 255 * amount),
                (int)Math.Min(255, color.G + 255 * amount),
                (int)Math.Min(255, color.B + 255 * amount));
        }

        public static Color Darken(Color color, float amount)
        {
            return Color.FromArgb(color.A,
                (int)Math.Max(0, color.R - 255 * amount),
                (int)Math.Max(0, color.G - 255 * amount),
                (int)Math.Max(0, color.B - 255 * amount));
        }

        // Bitmap.GetHicon() loses the alpha channel on some drivers, so the .ico
        // container is assembled by hand instead.
        public static Icon ToIcon(Bitmap bitmap)
        {
            using (var stream = new MemoryStream(BuildIco(new[] { bitmap })))
                return new Icon(stream);
        }

        public static byte[] BuildIco(Bitmap[] frames)
        {
            using (var stream = new MemoryStream())
            using (var writer = new BinaryWriter(stream))
            {
                writer.Write((ushort)0);              // reserved
                writer.Write((ushort)1);              // type: icon
                writer.Write((ushort)frames.Length);

                var images = new List<byte[]>();
                foreach (Bitmap frame in frames)
                {
                    // Vista and later read PNG entries; using them for the big
                    // frames keeps a 256px icon from costing a quarter megabyte.
                    images.Add(frame.Width >= 64 ? EncodePng(frame) : EncodeDib(frame));
                }

                int offset = 6 + 16 * frames.Length;
                for (int i = 0; i < frames.Length; i++)
                {
                    int size = frames[i].Width;
                    writer.Write((byte)(size >= 256 ? 0 : size));
                    writer.Write((byte)(size >= 256 ? 0 : size));
                    writer.Write((byte)0);            // palette entries
                    writer.Write((byte)0);            // reserved
                    writer.Write((ushort)1);          // colour planes
                    writer.Write((ushort)32);         // bits per pixel
                    writer.Write(images[i].Length);
                    writer.Write(offset);
                    offset += images[i].Length;
                }

                foreach (byte[] image in images)
                    writer.Write(image);

                writer.Flush();
                return stream.ToArray();
            }
        }

        private static byte[] EncodePng(Bitmap bitmap)
        {
            using (var stream = new MemoryStream())
            {
                bitmap.Save(stream, ImageFormat.Png);
                return stream.ToArray();
            }
        }

        // BITMAPINFOHEADER + bottom-up BGRA pixels + a 1bpp AND mask.
        private static byte[] EncodeDib(Bitmap bitmap)
        {
            int width = bitmap.Width;
            int height = bitmap.Height;
            int maskStride = ((width + 31) / 32) * 4;

            using (var stream = new MemoryStream())
            using (var writer = new BinaryWriter(stream))
            {
                writer.Write(40);                     // biSize
                writer.Write(width);
                writer.Write(height * 2);             // colour data plus mask
                writer.Write((ushort)1);
                writer.Write((ushort)32);
                writer.Write(0);                      // BI_RGB
                writer.Write(width * height * 4 + maskStride * height);
                writer.Write(0);
                writer.Write(0);
                writer.Write(0);
                writer.Write(0);

                BitmapData data = bitmap.LockBits(new Rectangle(0, 0, width, height),
                    ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                try
                {
                    var row = new byte[width * 4];
                    for (int y = height - 1; y >= 0; y--)
                    {
                        Marshal.Copy(new IntPtr(data.Scan0.ToInt64() + (long)y * data.Stride), row, 0, row.Length);
                        writer.Write(row);
                    }
                }
                finally
                {
                    bitmap.UnlockBits(data);
                }

                // Fully opaque mask: the 32bpp alpha channel does the shaping.
                var maskRow = new byte[maskStride];
                for (int y = 0; y < height; y++)
                    writer.Write(maskRow);

                writer.Flush();
                return stream.ToArray();
            }
        }
    }
}
