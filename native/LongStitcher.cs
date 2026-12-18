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
        public struct ShiftAnalysis
        {
            public int Shift;
            public double Match;
            public double Mean;
        }

        internal static byte[] ReadPixels(Bitmap bitmap, out int stride)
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
            return AnalyzeShift(previous, current).Shift;
        }

        public static ShiftAnalysis AnalyzeShift(Bitmap previous, Bitmap current)
        {
            ShiftAnalysis result = new ShiftAnalysis();
            if (previous == null || current == null || previous.Width != current.Width || previous.Height != current.Height) return result;
            int stride;
            byte[] prev = ReadPixels(previous, out stride);
            int currentStride;
            byte[] cur = ReadPixels(current, out currentStride);
            int width = previous.Width, height = previous.Height;
            if (width <= 0 || height <= 0) return result;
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
            if (identicalTotal > 0 && identicalSamples >= identicalTotal * 0.985) { result.Match = 1.0; return result; }
            int minOverlap = Math.Max(12, height / 5);
            int maxShift = Math.Max(1, height - minOverlap);
            if (maxShift > (int)(height * 0.72)) maxShift = Math.Max(1, (int)(height * 0.72));
            for (int shift = 4; shift <= maxShift; shift++)
            {
                int overlapRows = height - shift;
                int headerSkip = Math.Min(Math.Max(4, height / 18), Math.Max(0, overlapRows / 3));
                int sampleRows = overlapRows - headerSkip;
                if (sampleRows < 6) continue;
                int yStep = Math.Max(1, sampleRows / 48);
                int matched = 0, total = 0;
                double sum = 0, lumSum = 0, lumSq = 0;
                for (int y = headerSkip; y < overlapRows; y += yStep)
                {
                    int prevRow = (y + shift) * stride;
                    int curRow = y * currentStride;
                    for (int x = 0; x < width; x += xStep)
                    {
                        int pi = prevRow + x * 4;
                        int ci = curRow + x * 4;
                        int d = Math.Abs(prev[pi] - cur[ci]) + Math.Abs(prev[pi + 1] - cur[ci + 1]) + Math.Abs(prev[pi + 2] - cur[ci + 2]);
                        sum += d / 3.0;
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
                if (variance < 6.0) continue;
                if (match >= 0.62 && mean <= 20.0)
                {
                    bool better = match > result.Match + 0.015 || (Math.Abs(match - result.Match) <= 0.015 && mean < result.Mean);
                    if (better)
                    {
                        result.Match = match;
                        result.Mean = mean;
                        result.Shift = shift;
                    }
                }
            }
            if (result.Shift == 0) result.Mean = double.MaxValue;
            return result;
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

        /// <summary>
        /// Locate a whole frame vertically inside an already stitched image using sampled pixel
        /// evidence. Returns the best candidate; callers apply their own confidence threshold.
        /// </summary>
        public static bool FindBestVerticalOffset(Bitmap haystack, Bitmap needle, out int bestTop, out double bestMatch, out double bestMean)
        {
            bestTop = -1; bestMatch = 0; bestMean = double.MaxValue;
            if (haystack == null || needle == null || haystack.Width != needle.Width) return false;
            int w = needle.Width, h = needle.Height;
            int maxTop = haystack.Height - h;
            if (w <= 0 || h <= 0 || maxTop < 0) return false;
            int hStride, nStride;
            byte[] hay = ReadPixels(haystack, out hStride);
            byte[] cur = ReadPixels(needle, out nStride);
            int xStep = Math.Max(1, w / 32);
            int yStart = Math.Min(h - 1, Math.Max(0, h / 20));
            int yStep = Math.Max(1, (h - yStart) / 28);
            double lumSum = 0, lumSq = 0;
            int lumCount = 0;
            for (int y = yStart; y < h; y += yStep)
            {
                for (int x = 0; x < w; x += xStep)
                {
                    int i = y * nStride + x * 4;
                    double lum = (cur[i] + cur[i + 1] + cur[i + 2]) / 3.0;
                    lumSum += lum; lumSq += lum * lum; lumCount++;
                }
            }
            if (lumCount == 0) return false;
            double lumMean = lumSum / lumCount;
            if (lumSq / lumCount - lumMean * lumMean < 6.0) return false;
            for (int top = 0; top <= maxTop; top++)
            {
                int matched = 0, total = 0;
                double sum = 0;
                for (int y = yStart; y < h; y += yStep)
                {
                    int hi = (top + y) * hStride;
                    int ni = y * nStride;
                    for (int x = 0; x < w; x += xStep)
                    {
                        int hp = hi + x * 4, np = ni + x * 4;
                        int d = Math.Abs(hay[hp] - cur[np]) + Math.Abs(hay[hp + 1] - cur[np + 1]) + Math.Abs(hay[hp + 2] - cur[np + 2]);
                        sum += d / 3.0;
                        total++;
                        if (d <= 30) matched++;
                    }
                }
                if (total == 0) continue;
                double match = (double)matched / total;
                double mean = sum / total;
                if (match > bestMatch + 0.0001 || (Math.Abs(match - bestMatch) <= 0.0001 && mean < bestMean))
                {
                    bestTop = top; bestMatch = match; bestMean = mean;
                }
            }
            return bestTop >= 0;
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
        private Bitmap historyCache;
        private Bitmap lastAmbiguousFrame;
        private bool historyDirty = true;
        public int TotalHeight;
        public bool LimitReached;
        public bool LastFrameUnmatched;
        public bool LastFrameAmbiguous;
        public bool LastViewportChanged;
        public bool HasUnconfirmedSkipped;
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

        private void RememberFrame(Bitmap current)
        {
            if (lastAmbiguousFrame != null) { try { lastAmbiguousFrame.Dispose(); } catch { } lastAmbiguousFrame = null; }
            previousFrame.Dispose();
            previousFrame = CloneCurrent(current);
        }

        private void MarkAmbiguous(Bitmap current)
        {
            LastFrameUnmatched = true;
            LastFrameAmbiguous = true;
            HasUnconfirmedSkipped = true;
            if (lastAmbiguousFrame != null) { try { lastAmbiguousFrame.Dispose(); } catch { } }
            lastAmbiguousFrame = CloneCurrent(current);
        }

        private void InvalidateHistory()
        {
            historyDirty = true;
            if (historyCache != null) { try { historyCache.Dispose(); } catch { } historyCache = null; }
        }

        private static double Confidence(FrameMatcher.ShiftAnalysis value)
        {
            return value.Shift > 0 ? value.Match - value.Mean / 100.0 : 0.0;
        }

        /// <summary>
        /// Recognize a frame that has already appeared anywhere in the stitched image. This is
        /// used when adjacent-frame shift matching gives no trustworthy direction (large jumps,
        /// scrollbar drags, or ambiguous repeated layouts).
        /// </summary>
        public bool TryLocateInHistory(Bitmap current, out int locatedViewTop)
        {
            locatedViewTop = viewTop;
            if (current == null || TotalHeight < height) return false;
            if (historyCache == null || historyDirty)
            {
                try { historyCache = Compose(); historyDirty = false; }
                catch { historyDirty = true; return false; }
            }
            int top;
            double match, mean;
            if (!FrameMatcher.FindBestVerticalOffset(historyCache, current, out top, out match, out mean)) return false;
            if (match < 0.94 || mean > 8.0) return false;
            locatedViewTop = top + minTop;
            return true;
        }

        /// <summary>
        /// Direction: +1 means the viewport moved down (new rows at the bottom), -1 means it moved up
        /// (new rows at the top), 0 means no reliable movement. Returns newly captured pixel rows.
        /// </summary>
        public int AddFrame(Bitmap current, out int direction)
        {
            return AddFrame(current, 0, out direction);
        }

        /// <summary>
        /// directionHint: +1 only allow downward candidates, -1 only upward, 0 try both.
        /// The hint comes from calibrated mouse-wheel direction and is a hard gate when present.
        /// </summary>
        public int AddFrame(Bitmap current, int directionHint, out int direction)
        {
            direction = 0;
            LastShift = 0;
            LastFrameUnmatched = false;
            LastFrameAmbiguous = false;
            LastViewportChanged = false;
            if (current == null || current.Width != width || current.Height != height) return 0;
            if (!FrameMatcher.FramesDiffer(previousFrame, current))
            {
                if (lastAmbiguousFrame != null) { lastAmbiguousFrame.Dispose(); lastAmbiguousFrame = null; }
                return 0;
            }
            if (lastAmbiguousFrame != null && !FrameMatcher.FramesDiffer(lastAmbiguousFrame, current))
            {
                // Same unresolved frame again: remember where to continue waiting without
                // re-running expensive matching, and never append it.
                LastFrameUnmatched = true;
                LastFrameAmbiguous = true;
                return 0;
            }
            FrameMatcher.ShiftAnalysis down = FrameMatcher.AnalyzeShift(previousFrame, current);
            FrameMatcher.ShiftAnalysis up = FrameMatcher.AnalyzeShift(current, previousFrame);
            int chosenDir = 0;
            FrameMatcher.ShiftAnalysis chosen = new FrameMatcher.ShiftAnalysis();
            if (directionHint > 0)
            {
                if (down.Shift > 0) { chosenDir = 1; chosen = down; }
            }
            else if (directionHint < 0)
            {
                if (up.Shift > 0) { chosenDir = -1; chosen = up; }
            }
            else
            {
                bool hasDown = down.Shift > 0, hasUp = up.Shift > 0;
                if (hasDown && !hasUp) { chosenDir = 1; chosen = down; }
                else if (hasUp && !hasDown) { chosenDir = -1; chosen = up; }
                else if (hasDown && hasUp)
                {
                    double qd = Confidence(down), qu = Confidence(up);
                    double best = Math.Max(qd, qu);
                    if (Math.Abs(qd - qu) >= 0.04 && best >= 0.85)
                    {
                        chosenDir = qd > qu ? 1 : -1;
                        chosen = qd > qu ? down : up;
                    }
                }
            }
            // A direction hint only gates the candidate search; the content must still carry a
            // credible match. Weak evidence is left unresolved for the history lookup / prompt.
            if (chosenDir != 0 && chosen.Match < 0.90) chosenDir = 0;
            if (chosenDir != 0)
            {
                int oldViewTop = viewTop;
                int proposed = oldViewTop + (chosenDir > 0 ? chosen.Shift : -chosen.Shift);
                bool insideCaptured = proposed >= minTop && proposed + height <= maxBottom;
                if (insideCaptured)
                {
                    // Adjacent continuity proves this is already part of the stitched image:
                    // move only the viewport, append nothing.
                    viewTop = proposed;
                    direction = chosenDir;
                    LastShift = chosen.Shift;
                    LastViewportChanged = viewTop != oldViewTop;
                    RememberFrame(current);
                    return 0;
                }
                double quality = Confidence(chosen);
                double alternative = chosenDir > 0 ? Confidence(up) : Confidence(down);
                bool reliable = chosen.Match >= 0.95 || (quality >= 0.85 && quality - alternative >= 0.04);
                if (!reliable)
                {
                    int located;
                    if (TryLocateInHistory(current, out located))
                    {
                        viewTop = located;
                        direction = chosenDir;
                        LastShift = chosen.Shift;
                        LastViewportChanged = viewTop != oldViewTop;
                        RememberFrame(current);
                        return 0;
                    }
                    MarkAmbiguous(current);
                    return 0;
                }
                direction = chosenDir;
                LastShift = chosen.Shift;
                viewTop = proposed;
                LastViewportChanged = viewTop != oldViewTop;
                int added = 0;
                if (chosenDir > 0)
                {
                    int newBottom = viewTop + height;
                    if (newBottom > maxBottom)
                    {
                        int delta = newBottom - maxBottom;
                        if (delta > chosen.Shift) delta = chosen.Shift;
                        if ((long)TotalHeight + delta > maxHeight) LimitReached = true;
                        else
                        {
                            Bitmap strip = CropStrip(current, height - delta, width, delta);
                            bottomStrips.Add(strip);
                            maxBottom += delta;
                            TotalHeight += delta;
                            FramesAdded++;
                            added = delta;
                            InvalidateHistory();
                            if (TotalHeight + Math.Min(64, height / 8) >= maxHeight) LimitReached = true;
                        }
                    }
                }
                else
                {
                    int newTop = viewTop;
                    if (newTop < minTop)
                    {
                        int delta = minTop - newTop;
                        if (delta > chosen.Shift) delta = chosen.Shift;
                        if ((long)TotalHeight + delta > maxHeight) LimitReached = true;
                        else
                        {
                            Bitmap strip = CropStrip(current, 0, width, delta);
                            topStrips.Add(strip);
                            minTop -= delta;
                            TotalHeight += delta;
                            FramesAdded++;
                            added = delta;
                            InvalidateHistory();
                            if (TotalHeight + Math.Min(64, height / 8) >= maxHeight) LimitReached = true;
                        }
                    }
                }
                RememberFrame(current);
                return added;
            }
            int historyTop;
            if (TryLocateInHistory(current, out historyTop))
            {
                int old = viewTop;
                viewTop = historyTop;
                LastViewportChanged = viewTop != old;
                RememberFrame(current);
                return 0;
            }
            MarkAmbiguous(current);
            return 0;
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
            if (historyCache != null) historyCache.Dispose();
            if (lastAmbiguousFrame != null) lastAmbiguousFrame.Dispose();
            for (int i = 0; i < topStrips.Count; i++) topStrips[i].Dispose();
            for (int i = 0; i < bottomStrips.Count; i++) bottomStrips[i].Dispose();
            topStrips.Clear();
            bottomStrips.Clear();
        }
    }
}
