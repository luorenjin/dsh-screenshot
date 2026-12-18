using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Forms;

namespace DshScreenshot
{
    public static class Hashing
    {
        public static string Sha256Hex(byte[] data)
        {
            using (SHA256 sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(data);
                StringBuilder sb = new StringBuilder(hash.Length * 2);
                for (int i = 0; i < hash.Length; i++) sb.Append(hash[i].ToString("x2"));
                return sb.ToString();
            }
        }

        public static string Sha256File(string path)
        {
            using (SHA256 sha = SHA256.Create())
            using (FileStream stream = File.OpenRead(path))
            {
                byte[] hash = sha.ComputeHash(stream);
                StringBuilder sb = new StringBuilder(hash.Length * 2);
                for (int i = 0; i < hash.Length; i++) sb.Append(hash[i].ToString("x2"));
                return sb.ToString();
            }
        }
    }

    public static class ScreenCapturer
    {
        public static Bitmap Capture(Rectangle bounds)
        {
            if (bounds.Width <= 0 || bounds.Height <= 0) throw new CaptureFailure("CAPTURE_FAILED", "Monitor bounds are empty");
            IntPtr screenDc = NativeMethods.GetDC(IntPtr.Zero);
            if (screenDc == IntPtr.Zero) throw new CaptureFailure("CAPTURE_FAILED", "Unable to access the desktop device context");
            IntPtr memoryDc = IntPtr.Zero;
            IntPtr hBitmap = IntPtr.Zero;
            IntPtr old = IntPtr.Zero;
            try
            {
                memoryDc = NativeMethods.CreateCompatibleDC(screenDc);
                if (memoryDc == IntPtr.Zero) throw new CaptureFailure("CAPTURE_FAILED", "Unable to create a capture device context");
                hBitmap = NativeMethods.CreateCompatibleBitmap(screenDc, bounds.Width, bounds.Height);
                if (hBitmap == IntPtr.Zero) throw new CaptureFailure("CAPTURE_FAILED", "Unable to allocate a capture bitmap");
                old = NativeMethods.SelectObject(memoryDc, hBitmap);
                bool copied = NativeMethods.BitBlt(memoryDc, 0, 0, bounds.Width, bounds.Height, screenDc, bounds.X, bounds.Y, NativeMethods.SRCCOPY | NativeMethods.CAPTUREBLT);
                if (!copied) throw new CaptureFailure("CAPTURE_FAILED", "BitBlt failed with Win32 error " + Marshal.GetLastWin32Error());
                NativeMethods.SelectObject(memoryDc, old);
                old = IntPtr.Zero;
                Bitmap result = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format32bppArgb);
                using (Bitmap source = Image.FromHbitmap(hBitmap))
                using (Graphics g = Graphics.FromImage(result))
                {
                    g.Clear(Color.Black);
                    g.CompositingMode = CompositingMode.SourceOver;
                    g.InterpolationMode = InterpolationMode.NearestNeighbor;
                    g.PixelOffsetMode = PixelOffsetMode.Half;
                    g.DrawImage(source, new Rectangle(0, 0, bounds.Width, bounds.Height), new Rectangle(0, 0, bounds.Width, bounds.Height), GraphicsUnit.Pixel);
                }
                // A DDB capture has no meaningful alpha channel; force opaque sRGB pixels.
                Rectangle bitmapRect = new Rectangle(0, 0, result.Width, result.Height);
                BitmapData captureData = result.LockBits(bitmapRect, ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
                try
                {
                    byte[] pixels = new byte[captureData.Stride * result.Height];
                    Marshal.Copy(captureData.Scan0, pixels, 0, pixels.Length);
                    bool anyNonBlack = false;
                    for (int y = 0; y < result.Height; y++)
                    {
                        int row = y * captureData.Stride;
                        for (int x = 0; x < result.Width; x++)
                        {
                            int i = row + x * 4;
                            pixels[i + 3] = 255;
                            if (!anyNonBlack && (pixels[i] != 0 || pixels[i + 1] != 0 || pixels[i + 2] != 0)) anyNonBlack = true;
                        }
                    }
                    if (!anyNonBlack)
                    {
                        result.UnlockBits(captureData);
                        captureData = null;
                        result.Dispose();
                        throw new CaptureFailure("CAPTURE_FAILED", "Screen capture returned an all-black frame; the display may be protected or unavailable");
                    }
                    Marshal.Copy(pixels, 0, captureData.Scan0, pixels.Length);
                }
                finally
                {
                    if (captureData != null) result.UnlockBits(captureData);
                }
                return result;
            }
            catch (CaptureFailure) { throw; }
            catch (Exception ex) { throw new CaptureFailure("CAPTURE_FAILED", "Screen capture failed: " + ex.Message); }
            finally
            {
                if (old != IntPtr.Zero && memoryDc != IntPtr.Zero) NativeMethods.SelectObject(memoryDc, old);
                if (hBitmap != IntPtr.Zero) NativeMethods.DeleteObject(hBitmap);
                if (memoryDc != IntPtr.Zero) NativeMethods.DeleteDC(memoryDc);
                NativeMethods.ReleaseDC(IntPtr.Zero, screenDc);
            }
        }
    }

    public static class ImageOperations
    {
        public static Color LightNumberColor(Color background)
        {
            double luminance = 0.2126 * background.R + 0.7152 * background.G + 0.0722 * background.B;
            return luminance > 150 ? Color.FromArgb(255, 15, 15, 18) : Color.White;
        }

        public static Font MakeFont(float pixelSize, FontStyle style)
        {
            string[] families = new string[] { "Microsoft YaHei UI", "Microsoft YaHei", "Segoe UI", "Arial" };
            for (int i = 0; i < families.Length; i++)
            {
                try { return new Font(families[i], Math.Max(6f, pixelSize), style, GraphicsUnit.Pixel); }
                catch { }
            }
            return new Font(FontFamily.GenericSansSerif, Math.Max(6f, pixelSize), style, GraphicsUnit.Pixel);
        }

        public static SizeF MeasureText(string text, int fontSize)
        {
            if (String.IsNullOrEmpty(text)) return SizeF.Empty;
            using (Bitmap scratch = new Bitmap(8, 8))
            using (Graphics g = Graphics.FromImage(scratch))
            using (Font font = MakeFont(fontSize, FontStyle.Regular))
            using (StringFormat format = new StringFormat(StringFormat.GenericTypographic))
            {
                format.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces;
                return g.MeasureString(text, font, new PointF(0, 0), format);
            }
        }

        public static RectangleF AnnotationBounds(Annotation a)
        {
            switch (a.Kind)
            {
                case AnnotationKind.Pen:
                    if (a.Points == null || a.Points.Count == 0) return RectangleF.Empty;
                    float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
                    for (int i = 0; i < a.Points.Count; i++)
                    {
                        minX = Math.Min(minX, a.Points[i].X); minY = Math.Min(minY, a.Points[i].Y);
                        maxX = Math.Max(maxX, a.Points[i].X); maxY = Math.Max(maxY, a.Points[i].Y);
                    }
                    float pad = a.StrokeWidth;
                    return new RectangleF(minX - pad, minY - pad, maxX - minX + pad * 2, maxY - minY + pad * 2);
                case AnnotationKind.Arrow:
                    return RectangleF.FromLTRB(Math.Min(a.X, a.EndX) - 8, Math.Min(a.Y, a.EndY) - 8, Math.Max(a.X, a.EndX) + 8, Math.Max(a.Y, a.EndY) + 8);
                case AnnotationKind.Text:
                    if (a.W <= 0 || a.H <= 0)
                    {
                        SizeF measured = MeasureText(a.Text, a.FontSize);
                        a.W = measured.Width; a.H = measured.Height;
                    }
                    return new RectangleF(a.X, a.Y, a.W, a.H);
                case AnnotationKind.Number:
                    return new RectangleF(a.X - a.Radius, a.Y - a.Radius, a.Radius * 2, a.Radius * 2);
                default:
                    return new RectangleF(Math.Min(a.X, a.X + a.W), Math.Min(a.Y, a.Y + a.H), Math.Abs(a.W), Math.Abs(a.H));
            }
        }

        public static bool HitTest(Annotation a, PointF point)
        {
            RectangleF b = AnnotationBounds(a);
            return b.Contains(point) || (a.Kind == AnnotationKind.Rectangle || a.Kind == AnnotationKind.Ellipse || a.Kind == AnnotationKind.Mosaic || a.Kind == AnnotationKind.Blur
                ? RectangleF.Inflate(b, 5, 5).Contains(point) : false);
        }

        public static void DrawArrow(Graphics g, float x1, float y1, float x2, float y2, Color color, float width)
        {
            double dx = x2 - x1; double dy = y2 - y1;
            double length = Math.Sqrt(dx * dx + dy * dy);
            if (length < 1.0) return;
            float headLength = Math.Max(12f, width * 4.5f);
            float headWidth = Math.Max(10f, width * 3.4f);
            headLength = (float)Math.Min(headLength, length);
            double ux = dx / length; double uy = dy / length;
            float baseX = (float)(x2 - ux * headLength);
            float baseY = (float)(y2 - uy * headLength);
            using (Pen pen = new Pen(color, width))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Flat;
                pen.LineJoin = LineJoin.Round;
                g.DrawLine(pen, x1, y1, baseX, baseY);
            }
            float px = (float)(-uy); float py = (float)ux;
            PointF[] points = new PointF[3];
            points[0] = new PointF(x2, y2);
            points[1] = new PointF(baseX + px * headWidth / 2f, baseY + py * headWidth / 2f);
            points[2] = new PointF(baseX - px * headWidth / 2f, baseY - py * headWidth / 2f);
            using (SolidBrush brush = new SolidBrush(color)) g.FillPolygon(brush, points);
        }

        public static void DrawVectorAnnotation(Graphics g, Annotation a)
        {
            using (Pen pen = new Pen(a.Color, Math.Max(1, a.StrokeWidth)))
            using (SolidBrush brush = new SolidBrush(a.Color))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                pen.LineJoin = LineJoin.Round;
                switch (a.Kind)
                {
                    case AnnotationKind.Rectangle:
                        g.DrawRectangle(pen, Math.Min(a.X, a.X + a.W), Math.Min(a.Y, a.Y + a.H), Math.Abs(a.W), Math.Abs(a.H));
                        break;
                    case AnnotationKind.Ellipse:
                        g.DrawEllipse(pen, Math.Min(a.X, a.X + a.W), Math.Min(a.Y, a.Y + a.H), Math.Abs(a.W), Math.Abs(a.H));
                        break;
                    case AnnotationKind.Arrow:
                        DrawArrow(g, a.X, a.Y, a.EndX, a.EndY, a.Color, Math.Max(1, a.StrokeWidth));
                        break;
                    case AnnotationKind.Pen:
                        if (a.Points == null || a.Points.Count == 0) break;
                        if (a.Points.Count == 1)
                        {
                            float r = Math.Max(1f, a.StrokeWidth / 2f);
                            g.FillEllipse(brush, a.Points[0].X - r, a.Points[0].Y - r, r * 2, r * 2);
                        }
                        else
                        {
                            if (a.Points.Count >= 3)
                            {
                                using (GraphicsPath path = new GraphicsPath())
                                {
                                    path.AddCurve(a.Points.ToArray(), 0.5f);
                                    g.DrawPath(pen, path);
                                }
                            }
                            else g.DrawLines(pen, a.Points.ToArray());
                        }
                        break;
                    case AnnotationKind.Text:
                        if (String.IsNullOrEmpty(a.Text)) break;
                        using (Font font = MakeFont(a.FontSize, FontStyle.Regular))
                        using (StringFormat format = new StringFormat(StringFormat.GenericTypographic))
                        {
                            format.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces;
                            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                            g.DrawString(a.Text, font, brush, new PointF(a.X, a.Y), format);
                        }
                        break;
                    case AnnotationKind.Number:
                        g.FillEllipse(brush, a.X - a.Radius, a.Y - a.Radius, a.Radius * 2, a.Radius * 2);
                        using (Pen ring = new Pen(Color.FromArgb(210, 255, 255, 255), Math.Max(1f, a.StrokeWidth * 0.5f)))
                            g.DrawEllipse(ring, a.X - a.Radius, a.Y - a.Radius, a.Radius * 2, a.Radius * 2);
                        using (Font font = MakeFont(Math.Max(11f, a.Radius * 1.05f), FontStyle.Bold))
                        using (SolidBrush digit = new SolidBrush(LightNumberColor(a.Color)))
                        using (StringFormat centered = new StringFormat())
                        {
                            centered.Alignment = StringAlignment.Center;
                            centered.LineAlignment = StringAlignment.Center;
                            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                            g.DrawString(a.Number.ToString(), font, digit, new RectangleF(a.X - a.Radius, a.Y - a.Radius - 1, a.Radius * 2, a.Radius * 2), centered);
                        }
                        break;
                }
            }
        }

        public static GraphicsPath CirclePath(int width, int height)
        {
            GraphicsPath path = new GraphicsPath();
            path.AddEllipse(0, 0, width, height);
            return path;
        }

        public static void ApplyCircleClip(Graphics g, int width, int height)
        {
            using (GraphicsPath path = CirclePath(width, height))
            {
                g.SetClip(path, CombineMode.Replace);
            }
        }

        public static Bitmap ApplyCircleMask(Bitmap source)
        {
            int w = source.Width, h = source.Height;
            Bitmap target = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            Rectangle rect = new Rectangle(0, 0, w, h);
            BitmapData srcData = source.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            BitmapData dstData = target.LockBits(rect, ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            try
            {
                int srcStride = srcData.Stride;
                int dstStride = dstData.Stride;
                byte[] src = new byte[srcStride * h];
                byte[] dst = new byte[dstStride * h];
                Marshal.Copy(srcData.Scan0, src, 0, src.Length);
                double cx = w / 2.0, cy = h / 2.0;
                double radius = Math.Min(w, h) / 2.0 - 0.25;
                for (int y = 0; y < h; y++)
                {
                    for (int x = 0; x < w; x++)
                    {
                        double dx = x + 0.5 - cx, dy = y + 0.5 - cy;
                        double dist = Math.Sqrt(dx * dx + dy * dy);
                        double coverage = radius + 0.5 - dist;
                        if (coverage < 0) coverage = 0;
                        if (coverage > 1) coverage = 1;
                        int si = y * srcStride + x * 4;
                        int di = y * dstStride + x * 4;
                        if (coverage <= 0)
                        {
                            dst[di] = 0; dst[di + 1] = 0; dst[di + 2] = 0; dst[di + 3] = 0;
                        }
                        else
                        {
                            dst[di] = src[si]; dst[di + 1] = src[si + 1]; dst[di + 2] = src[si + 2];
                            dst[di + 3] = (byte)Math.Round(255.0 * coverage);
                        }
                    }
                }
                Marshal.Copy(dst, 0, dstData.Scan0, dst.Length);
            }
            finally
            {
                source.UnlockBits(srcData);
                target.UnlockBits(dstData);
            }
            return target;
        }

        private static void RestoreBaseAlpha(Bitmap canvas, Bitmap baseImage)
        {
            int w = canvas.Width, h = canvas.Height;
            Rectangle rect = new Rectangle(0, 0, w, h);
            BitmapData canvasData = canvas.LockBits(rect, ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
            BitmapData baseData = baseImage.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                int cs = canvasData.Stride, bs = baseData.Stride;
                byte[] c = new byte[cs * h];
                byte[] b = new byte[bs * h];
                Marshal.Copy(canvasData.Scan0, c, 0, c.Length);
                Marshal.Copy(baseData.Scan0, b, 0, b.Length);
                for (int y = 0; y < h; y++)
                {
                    for (int x = 0; x < w; x++)
                    {
                        int ci = y * cs + x * 4;
                        int bi = y * bs + x * 4;
                        byte alpha = b[bi + 3];
                        if (alpha == 0) { c[ci] = 0; c[ci + 1] = 0; c[ci + 2] = 0; c[ci + 3] = 0; }
                        else { c[ci + 3] = alpha; }
                    }
                }
                Marshal.Copy(c, 0, canvasData.Scan0, c.Length);
            }
            finally
            {
                canvas.UnlockBits(canvasData);
                baseImage.UnlockBits(baseData);
            }
        }

        private static int MosaicBlockSize(int strokeWidth)
        {
            if (strokeWidth <= 2) return 8;
            if (strokeWidth <= 5) return 14;
            return 24;
        }

        private static int BlurRadius(int strokeWidth)
        {
            if (strokeWidth <= 2) return 4;
            if (strokeWidth <= 5) return 8;
            return 14;
        }

        public static void Pixelate(Bitmap bitmap, int block)
        {
            int w = bitmap.Width, h = bitmap.Height;
            if (block < 2) block = 2;
            Rectangle rect = new Rectangle(0, 0, w, h);
            BitmapData data = bitmap.LockBits(rect, ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
            try
            {
                byte[] bytes = new byte[data.Stride * h];
                Marshal.Copy(data.Scan0, bytes, 0, bytes.Length);
                for (int by = 0; by < h; by += block)
                {
                    for (int bx = 0; bx < w; bx += block)
                    {
                        int xEnd = Math.Min(w, bx + block), yEnd = Math.Min(h, by + block);
                        long sb = 0, sg = 0, sr = 0, sa = 0, count = 0;
                        for (int y = by; y < yEnd; y++)
                        {
                            int row = y * data.Stride;
                            for (int x = bx; x < xEnd; x++)
                            {
                                int i = row + x * 4;
                                int a = bytes[i + 3];
                                if (a == 0) continue;
                                sb += bytes[i]; sg += bytes[i + 1]; sr += bytes[i + 2]; sa += a; count++;
                            }
                        }
                        if (count == 0) continue;
                        byte avgB = (byte)(sb / count), avgG = (byte)(sg / count), avgR = (byte)(sr / count), avgA = (byte)(sa / count);
                        for (int y = by; y < yEnd; y++)
                        {
                            int row = y * data.Stride;
                            for (int x = bx; x < xEnd; x++)
                            {
                                int i = row + x * 4;
                                if (bytes[i + 3] == 0) continue;
                                bytes[i] = avgB; bytes[i + 1] = avgG; bytes[i + 2] = avgR; bytes[i + 3] = avgA;
                            }
                        }
                    }
                }
                Marshal.Copy(bytes, 0, data.Scan0, bytes.Length);
            }
            finally { bitmap.UnlockBits(data); }
        }

        public static void BoxBlur(Bitmap bitmap, int radius)
        {
            if (radius < 1) return;
            int w = bitmap.Width, h = bitmap.Height;
            Rectangle rect = new Rectangle(0, 0, w, h);
            BitmapData data = bitmap.LockBits(rect, ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
            try
            {
                byte[] src = new byte[data.Stride * h];
                Marshal.Copy(data.Scan0, src, 0, src.Length);
                byte[] tmp = new byte[src.Length];
                int window = radius * 2 + 1;
                long[] sums = new long[4];
                for (int y = 0; y < h; y++)
                {
                    int row = y * data.Stride;
                    for (int c = 0; c < 4; c++) sums[c] = 0;
                    for (int dx = -radius; dx <= radius; dx++)
                    {
                        int x = Math.Max(0, Math.Min(w - 1, dx));
                        AddPremultiplied(src, row + x * 4, sums, 1);
                    }
                    for (int x = 0; x < w; x++)
                    {
                        WriteAveraged(tmp, row + x * 4, sums, window);
                        int removeX = Math.Max(0, Math.Min(w - 1, x - radius));
                        int addX = Math.Max(0, Math.Min(w - 1, x + radius + 1));
                        AddPremultiplied(src, row + removeX * 4, sums, -1);
                        AddPremultiplied(src, row + addX * 4, sums, 1);
                    }
                }
                for (int x = 0; x < w; x++)
                {
                    for (int c = 0; c < 4; c++) sums[c] = 0;
                    for (int dy = -radius; dy <= radius; dy++)
                    {
                        int y = Math.Max(0, Math.Min(h - 1, dy));
                        AddPremultiplied(tmp, y * data.Stride + x * 4, sums, 1);
                    }
                    for (int y = 0; y < h; y++)
                    {
                        WriteAveraged(src, y * data.Stride + x * 4, sums, window);
                        int removeY = Math.Max(0, Math.Min(h - 1, y - radius));
                        int addY = Math.Max(0, Math.Min(h - 1, y + radius + 1));
                        AddPremultiplied(tmp, removeY * data.Stride + x * 4, sums, -1);
                        AddPremultiplied(tmp, addY * data.Stride + x * 4, sums, 1);
                    }
                }
                Marshal.Copy(src, 0, data.Scan0, src.Length);
            }
            finally { bitmap.UnlockBits(data); }
        }

        // sums: [premulB, premulG, premulR, alphaSum] where premul = channel * alpha / 255.
        private static void AddPremultiplied(byte[] buffer, int index, long[] sums, int sign)
        {
            int a = buffer[index + 3];
            sums[3] += sign * a;
            if (a == 0) return;
            sums[0] += sign * ((long)buffer[index] * a / 255L);
            sums[1] += sign * ((long)buffer[index + 1] * a / 255L);
            sums[2] += sign * ((long)buffer[index + 2] * a / 255L);
        }

        private static void WriteAveraged(byte[] buffer, int index, long[] sums, int window)
        {
            long alphaSum = sums[3];
            if (alphaSum <= 0) { buffer[index] = 0; buffer[index + 1] = 0; buffer[index + 2] = 0; buffer[index + 3] = 0; return; }
            for (int c = 0; c < 3; c++)
            {
                long value = sums[c] * 255L / alphaSum;
                if (value < 0) value = 0; if (value > 255) value = 255;
                buffer[index + c] = (byte)value;
            }
            long avgAlpha = alphaSum / window;
            if (avgAlpha < 0) avgAlpha = 0; if (avgAlpha > 255) avgAlpha = 255;
            buffer[index + 3] = (byte)avgAlpha;
        }

        public static Bitmap Flatten(Bitmap baseImage, List<Annotation> items, bool circle, out string errorCode, out string errorMessage)
        {
            errorCode = null; errorMessage = null;
            Bitmap canvas = new Bitmap(baseImage.Width, baseImage.Height, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(canvas))
            {
                g.CompositingMode = CompositingMode.SourceCopy;
                g.DrawImage(baseImage, new Rectangle(0, 0, baseImage.Width, baseImage.Height), new Rectangle(0, 0, baseImage.Width, baseImage.Height), GraphicsUnit.Pixel);
            }
            try
            {
                using (Graphics g = Graphics.FromImage(canvas))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.CompositingQuality = CompositingQuality.HighQuality;
                    g.CompositingMode = CompositingMode.SourceOver;
                    if (circle) ApplyCircleClip(g, canvas.Width, canvas.Height);
                    for (int i = 0; i < items.Count; i++)
                    {
                        Annotation a = items[i];
                        if (a.Kind == AnnotationKind.Mosaic || a.Kind == AnnotationKind.Blur)
                        {
                            RectangleF bounds = AnnotationBounds(a);
                            int x = Math.Max(0, (int)Math.Floor(bounds.X));
                            int y = Math.Max(0, (int)Math.Floor(bounds.Y));
                            int rw = Math.Min(canvas.Width - x, (int)Math.Ceiling(bounds.Width));
                            int rh = Math.Min(canvas.Height - y, (int)Math.Ceiling(bounds.Height));
                            if (rw <= 0 || rh <= 0) continue;
                            Rectangle region = new Rectangle(x, y, rw, rh);
                            using (Bitmap temp = canvas.Clone(region, PixelFormat.Format32bppArgb))
                            {
                                if (a.Kind == AnnotationKind.Mosaic) Pixelate(temp, MosaicBlockSize(a.StrokeWidth));
                                else BoxBlur(temp, BlurRadius(a.StrokeWidth));
                                g.CompositingMode = CompositingMode.SourceCopy;
                                g.DrawImage(temp, region.X, region.Y, region.Width, region.Height);
                                g.CompositingMode = CompositingMode.SourceOver;
                            }
                        }
                        else DrawVectorAnnotation(g, a);
                    }
                }
                if (circle) RestoreBaseAlpha(canvas, baseImage);
                return canvas;
            }
            catch (Exception ex)
            {
                canvas.Dispose();
                errorCode = "EXPORT_FAILED";
                errorMessage = ex.Message;
                return null;
            }
        }

        public static byte[] EncodePng(Bitmap bitmap, bool preserveAlpha, out string error)
        {
            error = null;
            try
            {
                using (MemoryStream stream = new MemoryStream())
                {
                    if (preserveAlpha)
                    {
                        using (Bitmap copy = new Bitmap(bitmap.Width, bitmap.Height, PixelFormat.Format32bppArgb))
                        {
                            using (Graphics g = Graphics.FromImage(copy))
                            {
                                g.CompositingMode = CompositingMode.SourceCopy;
                                g.DrawImage(bitmap, new Rectangle(0, 0, bitmap.Width, bitmap.Height), new Rectangle(0, 0, bitmap.Width, bitmap.Height), GraphicsUnit.Pixel);
                            }
                            copy.Save(stream, ImageFormat.Png);
                        }
                    }
                    else
                    {
                        using (Bitmap opaque = new Bitmap(bitmap.Width, bitmap.Height, PixelFormat.Format24bppRgb))
                        {
                            using (Graphics g = Graphics.FromImage(opaque))
                            {
                                g.CompositingMode = CompositingMode.SourceCopy;
                                g.DrawImage(bitmap, new Rectangle(0, 0, bitmap.Width, bitmap.Height), new Rectangle(0, 0, bitmap.Width, bitmap.Height), GraphicsUnit.Pixel);
                            }
                            opaque.Save(stream, ImageFormat.Png);
                        }
                    }
                    byte[] bytes = stream.ToArray();
                    if (bytes.Length < 8 || bytes[0] != 0x89 || bytes[1] != 0x50 || bytes[2] != 0x4E || bytes[3] != 0x47)
                    {
                        error = "PNG encoder did not produce a PNG stream";
                        return null;
                    }
                    return bytes;
                }
            }
            catch (Exception ex) { error = ex.Message; return null; }
        }

        public static bool TryCreateSlices(Bitmap full, string directory, ImageLimits budget, out List<ArtifactInfo> slices, out string failureCode, out string failureMessage)
        {
            slices = new List<ArtifactInfo>();
            failureCode = null; failureMessage = null;
            int width = full.Width, height = full.Height;
            if (width > budget.MaxDimension || (long)width > budget.MaxPixels)
            {
                failureCode = "UNSPLITABLE_WIDTH"; failureMessage = "Image width exceeds the safe single-image budget"; return false;
            }
            int minHeight = Math.Min(32, height);
            int initial = (int)Math.Min((long)height, Math.Min(budget.MaxPixels / width, (long)budget.MaxDimension));
            if (initial < minHeight)
            {
                failureCode = "UNSPLITABLE_WIDTH"; failureMessage = "Width leaves no readable slice height within the pixel budget"; return false;
            }
            int sliceHeight = initial;
            bool reducedForBytes = false;
            for (int attempt = 0; attempt < 80; attempt++)
            {
                List<int> starts = new List<int>();
                int overlap = Math.Min(64, Math.Max(1, sliceHeight / 4));
                if (sliceHeight >= height) starts.Add(0);
                else
                {
                    int step = sliceHeight - overlap;
                    int lastStart = height - sliceHeight;
                    int start = 0;
                    while (true)
                    {
                        starts.Add(start);
                        if (start >= lastStart) break;
                        start = Math.Min(start + step, lastStart);
                    }
                }
                if (starts.Count > budget.MaxImagesPerMessage)
                {
                    failureCode = reducedForBytes ? "UNSPLITABLE_WIDTH" : "TOO_MANY_TILES";
                    failureMessage = (reducedForBytes ? "Safe byte-sized tiles would need " : "Need ") + starts.Count + " tiles; limit is " + budget.MaxImagesPerMessage;
                    return false;
                }
                List<byte[]> encoded = new List<byte[]>();
                bool tooLarge = false;
                long total = 0;
                string encodeError = null;
                for (int i = 0; i < starts.Count; i++)
                {
                    using (Bitmap tile = new Bitmap(width, sliceHeight, PixelFormat.Format24bppRgb))
                    {
                        using (Graphics g = Graphics.FromImage(tile))
                        {
                            g.CompositingMode = CompositingMode.SourceCopy;
                            g.DrawImage(full, new Rectangle(0, 0, width, sliceHeight), new Rectangle(0, starts[i], width, sliceHeight), GraphicsUnit.Pixel);
                        }
                        byte[] bytes = EncodePng(tile, false, out encodeError);
                        if (bytes == null) { failureCode = "EXPORT_FAILED"; failureMessage = encodeError; return false; }
                        if (bytes.Length > budget.MaxBytes) { tooLarge = true; break; }
                        total += bytes.Length;
                        encoded.Add(bytes);
                    }
                }
                if (!tooLarge)
                {
                    if (total > budget.MaxMessageImageBytes)
                    {
                        failureCode = "UNSPLITABLE_WIDTH"; failureMessage = "Aggregate tile bytes exceed the message image budget"; return false;
                    }
                    try
                    {
                        for (int i = 0; i < encoded.Count; i++)
                        {
                            string path = Path.Combine(directory, "slice-" + (i + 1).ToString("00") + ".png");
                            File.WriteAllBytes(path, encoded[i]);
                            ArtifactInfo info = new ArtifactInfo();
                            info.Path = path; info.Width = width; info.Height = sliceHeight; info.Bytes = encoded[i].Length; info.Sha256 = Hashing.Sha256Hex(encoded[i]);
                            slices.Add(info);
                        }
                        return true;
                    }
                    catch (Exception ex)
                    {
                        failureCode = "EXPORT_FAILED"; failureMessage = "Writing slices failed: " + ex.Message; slices.Clear(); return false;
                    }
                }
                if (sliceHeight <= minHeight)
                {
                    failureCode = "UNSPLITABLE_WIDTH"; failureMessage = "Even the minimum readable tile height exceeds the byte budget"; return false;
                }
                reducedForBytes = true;
                sliceHeight = Math.Max(minHeight, (int)Math.Floor(sliceHeight * 0.85));
            }
            failureCode = "UNSPLITABLE_WIDTH"; failureMessage = "Unable to find a safe slicing plan"; return false;
        }

        public static string UniqueScreenshotPath(string directory, DateTime localTime, out string error)
        {
            error = null;
            try
            {
                Directory.CreateDirectory(directory);
                string stem = "DSH Screenshot " + localTime.ToString("yyyy-MM-dd HH-mm-ss");
                for (int i = 1; i < 10000; i++)
                {
                    string suffix = i == 1 ? "" : " (" + i + ")";
                    string candidate = Path.Combine(directory, stem + suffix + ".png");
                    if (!File.Exists(candidate)) return candidate;
                }
                error = "Unable to allocate a unique screenshot file name";
                return null;
            }
            catch (Exception ex) { error = ex.Message; return null; }
        }

        public static bool WriteFileExclusive(string path, byte[] bytes, out string error)
        {
            error = null;
            try
            {
                string dir = Path.GetDirectoryName(path);
                if (!String.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                using (FileStream fs = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    fs.Write(bytes, 0, bytes.Length);
                    fs.Flush(true);
                }
                return true;
            }
            catch (Exception ex) { error = ex.Message; return false; }
        }
    }

    public static class ClipboardWriter
    {
        private static byte[] BuildDibV5(Bitmap bitmap)
        {
            int w = bitmap.Width, h = bitmap.Height;
            Rectangle rect = new Rectangle(0, 0, w, h);
            BitmapData data = bitmap.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            byte[] pixels = new byte[data.Stride * h];
            try { Marshal.Copy(data.Scan0, pixels, 0, pixels.Length); }
            finally { bitmap.UnlockBits(data); }
            using (MemoryStream stream = new MemoryStream())
            using (BinaryWriter bw = new BinaryWriter(stream))
            {
                bw.Write((uint)124); // bV5Size
                bw.Write((int)w);
                bw.Write((int)h);
                bw.Write((ushort)1);
                bw.Write((ushort)32);
                bw.Write((uint)NativeMethods.BI_BITFIELDS);
                bw.Write((uint)(w * h * 4));
                bw.Write((int)0); bw.Write((int)0);
                bw.Write((uint)0); bw.Write((uint)0);
                bw.Write((uint)0x00FF0000); bw.Write((uint)0x0000FF00); bw.Write((uint)0x000000FF); bw.Write((uint)0xFF000000);
                bw.Write((uint)0x73524742); // LCS_sRGB
                for (int i = 0; i < 36; i++) bw.Write((byte)0); // CIEXYZTRIPLE endpoints
                bw.Write((uint)0); bw.Write((uint)0); bw.Write((uint)0);
                bw.Write((uint)0); // bV5Intent
                bw.Write((uint)0); bw.Write((uint)0); bw.Write((uint)0);
                for (int y = h - 1; y >= 0; y--)
                {
                    int rowStart = y * data.Stride;
                    bw.Write(pixels, rowStart, w * 4);
                }
                return stream.ToArray();
            }
        }

        public static bool TryWrite(Bitmap bitmap, byte[] pngBytes, bool preserveAlpha, out string error)
        {
            error = null;
            try
            {
                DataObject data = new DataObject();
                data.SetData("PNG", false, new MemoryStream(pngBytes, false));
                data.SetData("image/png", false, new MemoryStream(pngBytes, false));
                byte[] dib = BuildDibV5(bitmap);
                data.SetData(DataFormats.Dib, false, new MemoryStream(dib, false));
                using (Bitmap copy = new Bitmap(bitmap.Width, bitmap.Height, PixelFormat.Format32bppArgb))
                {
                    using (Graphics g = Graphics.FromImage(copy))
                    {
                        g.CompositingMode = CompositingMode.SourceCopy;
                        g.DrawImage(bitmap, new Rectangle(0, 0, bitmap.Width, bitmap.Height), new Rectangle(0, 0, bitmap.Width, bitmap.Height), GraphicsUnit.Pixel);
                    }
                    data.SetData(DataFormats.Bitmap, true, copy.Clone());
                }
                Clipboard.SetDataObject(data, true, 6, 100);
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }
    }
}
