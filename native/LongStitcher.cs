using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace DshScreenshot
{
    public static class FrameMatcher
    {
        private static byte[] ReadPixels(Bitmap bitmap, out int stride)
        {
            Rectangle rect = new Rectangle(0, 0, bitmap.Width, bitmap.Height);
            BitmapData data = bitmap.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                stride = data.Stride;
                byte[] bytes = new byte[data.Stride * bitmap.Height];
                Marshal.Copy(data.Scan0, bytes, 0, bytes.Length);
                return bytes;
            }
            finally { bitmap.UnlockBits(data); }
        }

        public static int EstimateShift(Bitmap previous, Bitmap current)
        {
            int stride;
            byte[] prev = ReadPixels(previous, out stride);
            int currentStride;
            byte[] cur = ReadPixels(current, out currentStride);
            return EstimateShift(prev, stride, cur, currentStride, previous.Width, previous.Height);
        }

        /// <summary>Cheap sampled change check used to distinguish an unchanged frame from lost overlap.</summary>
        public static bool FramesDiffer(Bitmap previous, Bitmap current)
        {
            if (previous == null || current == null || previous.Width != current.Width || previous.Height != current.Height) return true;
            int stride;
            byte[] prev = ReadPixels(previous, out stride);
            int currentStride;
            byte[] cur = ReadPixels(current, out currentStride);
            int width = previous.Width, height = previous.Height;
            int xStep = Math.Max(1, width / 56);
            int identicalSamples = 0, identicalTotal = 0;
            for (int y = 0; y < height; y += Math.Max(1, height / 48))
            {
                for (int x = 0; x < width; x += xStep)
                {
                    int pi = y * stride + x * 4;
                    int ci = y * currentStride + x * 4;
                    int diff = Math.Abs(prev[pi] - cur[ci]) + Math.Abs(prev[pi + 1] - cur[ci + 1]) + Math.Abs(prev[pi + 2] - cur[ci + 2]);
                    identicalTotal++;
                    if (diff <= 9) identicalSamples++;
                }
            }
            return identicalTotal == 0 || identicalSamples < identicalTotal * 0.985;
        }

        /**
         * Estimate how many pixels current has scrolled upward relative to previous.
         * Returns 0 when frames are unchanged/ambiguous or no reliable overlap exists.
         */
        public static int EstimateShift(byte[] prev, int prevStride, byte[] cur, int curStride, int width, int height)
        {
            if (width <= 0 || height <= 0 || prev == null || cur == null) return 0;
            int xStep = Math.Max(1, width / 56);
            int compareW = Math.Max(1, (width - xStep) / xStep);
            // First detect an unchanged frame (ignore the mouse caret and single-pixel noise).
            int identicalSamples = 0, identicalTotal = 0;
            for (int y = 0; y < height; y += Math.Max(1, height / 48))
            {
                for (int x = 0; x < width; x += xStep)
                {
                    int pi = y * prevStride + x * 4;
                    int ci = y * curStride + x * 4;
                    int diff = Math.Abs(prev[pi] - cur[ci]) + Math.Abs(prev[pi + 1] - cur[ci + 1]) + Math.Abs(prev[pi + 2] - cur[ci + 2]);
                    identicalTotal++;
                    if (diff <= 9) identicalSamples++;
                }
            }
            if (identicalTotal > 0 && identicalSamples >= identicalTotal * 0.985) return 0;

            int minOverlap = Math.Max(12, height / 5);
            int maxShift = Math.Max(1, height - minOverlap);
            if (maxShift > (int)(height * 0.72)) maxShift = Math.Max(1, (int)(height * 0.72));
            int bestShift = 0;
            double bestMatch = 0.0;
            double bestMean = double.MaxValue;
            for (int shift = 4; shift <= maxShift; shift++)
            {
                int overlapRows = height - shift;
                int headerSkip = Math.Min(Math.Max(4, height / 18), Math.Max(0, overlapRows / 3));
                int sampleRows = overlapRows - headerSkip;
                if (sampleRows < 6) continue;
                int yStep = Math.Max(1, sampleRows / 48);
                int matched = 0, total = 0;
                double sum = 0;
                double lumSum = 0;
                double lumSq = 0;
                for (int y = headerSkip; y < overlapRows; y += yStep)
                {
                    int prevRow = (y + shift) * prevStride;
                    int curRow = y * curStride;
                    for (int x = 0; x < width; x += xStep)
                    {
                        int pi = prevRow + x * 4;
                        int ci = curRow + x * 4;
                        int d = Math.Abs(prev[pi] - cur[ci]) + Math.Abs(prev[pi + 1] - cur[ci + 1]) + Math.Abs(prev[pi + 2] - cur[ci + 2]);
                        double avg = d / 3.0;
                        sum += avg;
                        double lum = (cur[ci] + cur[ci + 1] + cur[ci + 2]) / 3.0;
                        lumSum += lum;
                        lumSq += lum * lum;
                        total++;
                        if (d <= 30) matched++;
                    }
                }
                if (total < 16) continue;
                double mean = sum / total;
                double lumMean = lumSum / total;
                double variance = lumSq / total - lumMean * lumMean;
                double match = (double)matched / (double)total;
                // Uniform regions have no trustworthy correlation evidence.
                if (variance < 6.0) continue;
                if (match >= 0.62 && mean <= 20.0)
                {
                    bool better = match > bestMatch + 0.015 || (Math.Abs(match - bestMatch) <= 0.015 && mean < bestMean);
                    if (better)
                    {
                        bestMatch = match;
                        bestMean = mean;
                        bestShift = shift;
                    }
                }
            }
            return bestShift;
        }
    }

    internal static class LongPreviewRender
    {
        public static Bitmap Build(int width, int totalHeight, int maxWidth, int maxHeight, List<Bitmap> bands)
        {
            if (width <= 0 || totalHeight <= 0 || bands == null || bands.Count == 0) return null;
            double scale = Math.Min((double)maxWidth / width, (double)maxHeight / totalHeight);
            if (scale > 1.0) scale = 1.0;
            int destW = Math.Max(1, (int)Math.Round(width * scale));
            int destH = Math.Max(1, (int)Math.Round(totalHeight * scale));
            double scaleY = (double)destH / totalHeight;
            Bitmap result = new Bitmap(destW, destH, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(result))
            {
                g.CompositingMode = CompositingMode.SourceCopy;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                int sourceY = 0;
                int destinationY = 0;
                for (int i = 0; i < bands.Count; i++)
                {
                    Bitmap band = bands[i];
                    int nextSourceY = sourceY + band.Height;
                    int nextDestinationY = (int)Math.Round(nextSourceY * scaleY);
                    int bandDestH = Math.Max(1, nextDestinationY - destinationY);
                    g.DrawImage(band, new Rectangle(0, destinationY, destW, bandDestH), new Rectangle(0, 0, band.Width, band.Height), GraphicsUnit.Pixel);
                    sourceY = nextSourceY;
                    destinationY = nextDestinationY;
                }
            }
            return result;
        }
    }

    public sealed class LongCaptureAccumulator : IDisposable
    {
        private readonly int width;
        private readonly int height;
        private readonly int maxHeight;
        private readonly List<Bitmap> strips = new List<Bitmap>();
        private Bitmap initialFrame;
        private Bitmap previousFrame;
        public int TotalHeight;
        public bool LimitReached;
        public int LastShift;
        public int FramesAdded;

        public LongCaptureAccumulator(Bitmap initialFrame, ImageLimits limits)
        {
            width = initialFrame.Width;
            height = initialFrame.Height;
            long pixelCap = 64000000L;
            int capByPixels = (int)Math.Min(65000L, pixelCap / Math.Max(1, width));
            maxHeight = Math.Max(height, capByPixels);
            this.initialFrame = new Bitmap(initialFrame.Width, initialFrame.Height, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(this.initialFrame))
            {
                g.CompositingMode = CompositingMode.SourceCopy;
                g.DrawImage(initialFrame, new Rectangle(0, 0, width, height), new Rectangle(0, 0, width, height), GraphicsUnit.Pixel);
            }
            previousFrame = new Bitmap(this.initialFrame.Width, this.initialFrame.Height, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(previousFrame))
            {
                g.CompositingMode = CompositingMode.SourceCopy;
                g.DrawImage(this.initialFrame, new Rectangle(0, 0, width, height), new Rectangle(0, 0, width, height), GraphicsUnit.Pixel);
            }
            TotalHeight = height;
        }

        public int MaxHeight { get { return maxHeight; } }
        public int FrameHeight { get { return height; } }
        public int ViewportTop { get { return Math.Max(0, TotalHeight - height); } }

        public Bitmap BuildPreview(int maxWidth, int maxHeight)
        {
            List<Bitmap> bands = new List<Bitmap>(strips.Count + 1);
            bands.Add(initialFrame);
            bands.AddRange(strips);
            return LongPreviewRender.Build(width, TotalHeight, maxWidth, maxHeight, bands);
        }

        public int AddFrame(Bitmap current)
        {
            LastShift = 0;
            if (current.Width != width || current.Height != height) return 0;
            int shift = FrameMatcher.EstimateShift(previousFrame, current);
            if (shift <= 0) return 0;
            if ((long)TotalHeight + shift > maxHeight)
            {
                LimitReached = true;
                return 0;
            }
            Bitmap strip = new Bitmap(width, shift, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(strip))
            {
                g.CompositingMode = CompositingMode.SourceCopy;
                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.Half;
                g.DrawImage(current, new Rectangle(0, 0, width, shift), new Rectangle(0, height - shift, width, shift), GraphicsUnit.Pixel);
            }
            strips.Add(strip);
            TotalHeight += shift;
            LastShift = shift;
            FramesAdded++;
            previousFrame.Dispose();
            previousFrame = new Bitmap(current.Width, current.Height, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(previousFrame))
            {
                g.CompositingMode = CompositingMode.SourceCopy;
                g.DrawImage(current, new Rectangle(0, 0, width, height), new Rectangle(0, 0, width, height), GraphicsUnit.Pixel);
            }
            if (TotalHeight + Math.Min(64, height / 8) >= maxHeight) LimitReached = true;
            return shift;
        }

        public Bitmap Compose()
        {
            Bitmap result = new Bitmap(width, TotalHeight, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(result))
            {
                g.CompositingMode = CompositingMode.SourceCopy;
                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.Half;
                g.DrawImage(initialFrame, new Rectangle(0, 0, width, height), new Rectangle(0, 0, width, height), GraphicsUnit.Pixel);
                // The first frame occupies 0..height-1. strips are appended below it.
                int y = height;
                for (int i = 0; i < strips.Count; i++)
                {
                    g.DrawImage(strips[i], new Rectangle(0, y, width, strips[i].Height), new Rectangle(0, 0, width, strips[i].Height), GraphicsUnit.Pixel);
                    y += strips[i].Height;
                }
            }
            return result;
        }

        public void Dispose()
        {
            if (initialFrame != null) { initialFrame.Dispose(); initialFrame = null; }
            if (previousFrame != null) { previousFrame.Dispose(); previousFrame = null; }
            for (int i = 0; i < strips.Count; i++) strips[i].Dispose();
            strips.Clear();
        }
    }

    /// <summary>
    /// Bidirectional accumulator for user-driven scrolling. The viewport can move down or up;
    /// only newly exposed strips above (prepended) or below (appended) the captured extent are
    /// added, so scrolling back through known content does not duplicate it.
    /// </summary>
    public sealed class ManualLongAccumulator : IDisposable
    {
        private readonly int width;
        private readonly int height;
        private readonly int maxHeight;
        private readonly Bitmap initialFrame;
        private Bitmap previousFrame;
        private readonly List<Bitmap> topStrips = new List<Bitmap>();
        private readonly List<Bitmap> bottomStrips = new List<Bitmap>();
        private int minTop;
        private int maxBottom;
        private int viewTop;
        public int TotalHeight;
        public bool LimitReached;
        public bool LastFrameUnmatched;
        public int FramesAdded;
        public int LastShift;

        public ManualLongAccumulator(Bitmap initialFrame, ImageLimits limits)
        {
            width = initialFrame.Width;
            height = initialFrame.Height;
            long pixelCap = 64000000L;
            int capByPixels = (int)Math.Min(65000L, pixelCap / Math.Max(1, width));
            maxHeight = Math.Max(height, capByPixels);
            this.initialFrame = new Bitmap(initialFrame.Width, initialFrame.Height, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(this.initialFrame))
            {
                g.CompositingMode = CompositingMode.SourceCopy;
                g.DrawImage(initialFrame, new Rectangle(0, 0, width, height), new Rectangle(0, 0, width, height), GraphicsUnit.Pixel);
            }
            previousFrame = new Bitmap(this.initialFrame.Width, this.initialFrame.Height, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(previousFrame))
            {
                g.CompositingMode = CompositingMode.SourceCopy;
                g.DrawImage(this.initialFrame, new Rectangle(0, 0, width, height), new Rectangle(0, 0, width, height), GraphicsUnit.Pixel);
            }
            TotalHeight = height;
            minTop = 0;
            maxBottom = height;
            viewTop = 0;
        }

        public int MaxHeight { get { return maxHeight; } }
        public int ViewTop { get { return viewTop; } }
        public int ViewportTop { get { return Math.Max(0, Math.Min(TotalHeight - height, viewTop - minTop)); } }
        public int FrameHeight { get { return height; } }

        public Bitmap BuildPreview(int maxWidth, int maxHeight)
        {
            List<Bitmap> bands = new List<Bitmap>(topStrips.Count + bottomStrips.Count + 1);
            for (int i = topStrips.Count - 1; i >= 0; i--) bands.Add(topStrips[i]);
            bands.Add(initialFrame);
            bands.AddRange(bottomStrips);
            return LongPreviewRender.Build(width, TotalHeight, maxWidth, maxHeight, bands);
        }

        private Bitmap CloneCurrent(Bitmap current)
        {
            Bitmap copy = new Bitmap(width, height, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(copy))
            {
                g.CompositingMode = CompositingMode.SourceCopy;
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                g.DrawImage(current, new Rectangle(0, 0, width, height), new Rectangle(0, 0, width, height), GraphicsUnit.Pixel);
            }
            return copy;
        }

        private static Bitmap CropStrip(Bitmap current, int y, int width, int stripHeight)
        {
            Bitmap strip = new Bitmap(width, stripHeight, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(strip))
            {
                g.CompositingMode = CompositingMode.SourceCopy;
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                g.DrawImage(current, new Rectangle(0, 0, width, stripHeight), new Rectangle(0, y, width, stripHeight), GraphicsUnit.Pixel);
            }
            return strip;
        }

        /// <summary>
        /// Direction: +1 means the viewport moved down (new rows at the bottom), -1 means it moved up
        /// (new rows at the top), 0 means no reliable movement. Returns newly captured pixel rows.
        /// </summary>
        public int AddFrame(Bitmap current, out int direction)
        {
            direction = 0;
            LastShift = 0;
            LastFrameUnmatched = false;
            if (current == null || current.Width != width || current.Height != height) return 0;
            int downShift = FrameMatcher.EstimateShift(previousFrame, current);
            int upShift = 0;
            if (downShift <= 0) upShift = FrameMatcher.EstimateShift(current, previousFrame);
            if (downShift <= 0 && upShift <= 0)
            {
                LastFrameUnmatched = FrameMatcher.FramesDiffer(previousFrame, current);
                return 0;
            }
            int added = 0;
            if (downShift > 0)
            {
                direction = 1;
                LastShift = downShift;
                viewTop += downShift;
                int newBottom = viewTop + height;
                if (newBottom > maxBottom)
                {
                    int delta = newBottom - maxBottom;
                    if (delta > downShift) delta = downShift;
                    if ((long)TotalHeight + delta > maxHeight) LimitReached = true;
                    else
                    {
                        Bitmap strip = CropStrip(current, height - delta, width, delta);
                        bottomStrips.Add(strip);
                        maxBottom += delta;
                        TotalHeight += delta;
                        FramesAdded++;
                        added = delta;
                        if (TotalHeight + Math.Min(64, height / 8) >= maxHeight) LimitReached = true;
                    }
                }
            }
            else if (upShift > 0)
            {
                direction = -1;
                LastShift = upShift;
                viewTop -= upShift;
                int newTop = viewTop;
                if (newTop < minTop)
                {
                    int delta = minTop - newTop;
                    if (delta > upShift) delta = upShift;
                    if ((long)TotalHeight + delta > maxHeight) LimitReached = true;
                    else
                    {
                        Bitmap strip = CropStrip(current, 0, width, delta);
                        topStrips.Add(strip);
                        minTop -= delta;
                        TotalHeight += delta;
                        FramesAdded++;
                        added = delta;
                        if (TotalHeight + Math.Min(64, height / 8) >= maxHeight) LimitReached = true;
                    }
                }
            }
            previousFrame.Dispose();
            previousFrame = CloneCurrent(current);
            return added;
        }

        public Bitmap Compose()
        {
            Bitmap result = new Bitmap(width, TotalHeight, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(result))
            {
                g.CompositingMode = CompositingMode.SourceCopy;
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                int y = 0;
                for (int i = topStrips.Count - 1; i >= 0; i--)
                {
                    g.DrawImage(topStrips[i], new Rectangle(0, y, width, topStrips[i].Height), new Rectangle(0, 0, width, topStrips[i].Height), GraphicsUnit.Pixel);
                    y += topStrips[i].Height;
                }
                g.DrawImage(initialFrame, new Rectangle(0, y, width, height), new Rectangle(0, 0, width, height), GraphicsUnit.Pixel);
                y += height;
                for (int i = 0; i < bottomStrips.Count; i++)
                {
                    g.DrawImage(bottomStrips[i], new Rectangle(0, y, width, bottomStrips[i].Height), new Rectangle(0, 0, width, bottomStrips[i].Height), GraphicsUnit.Pixel);
                    y += bottomStrips[i].Height;
                }
            }
            return result;
        }

        public void Dispose()
        {
            if (initialFrame != null) initialFrame.Dispose();
            if (previousFrame != null) previousFrame.Dispose();
            for (int i = 0; i < topStrips.Count; i++) topStrips[i].Dispose();
            for (int i = 0; i < bottomStrips.Count; i++) bottomStrips[i].Dispose();
            topStrips.Clear();
            bottomStrips.Clear();
        }
    }
}
