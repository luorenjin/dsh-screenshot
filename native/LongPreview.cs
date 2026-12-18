using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace DshScreenshot
{
    /// <summary>
    /// Non-activating live overview of the image being stitched. It shows the full captured
    /// canvas scaled to fit, plus a blue window marking the current viewport in the stack.
    /// </summary>
    public sealed class LongPreviewForm : Form
    {
        public const int PreviewMaxWidth = 640;
        public const int PreviewMaxHeight = 1040;
        private readonly bool chinese;
        private readonly float uiScale;
        private readonly Font headingFont;
        private readonly Font hintFont;
        private Bitmap preview;
        private float viewportTopRatio;
        private float viewportHeightRatio;
        private bool excludedFromCapture;

        public LongPreviewForm()
        {
            chinese = System.Globalization.CultureInfo.CurrentUICulture.Name.StartsWith("zh", StringComparison.OrdinalIgnoreCase);
            float dpiScale = 1f;
            try { using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) dpiScale = Math.Max(1f, Math.Min(3f, g.DpiX / 96f)); } catch { }
            uiScale = dpiScale;
            this.AutoScaleMode = AutoScaleMode.None;
            this.FormBorderStyle = FormBorderStyle.None;
            this.StartPosition = FormStartPosition.Manual;
            this.TopMost = true;
            this.ShowInTaskbar = false;
            this.BackColor = UiPalette.Surface;
            this.Text = "DSH Screenshot Preview";
            this.AccessibleName = chinese ? "长截屏实时预览" : "Live scrolling-screenshot preview";
            this.AccessibleDescription = chinese ? "显示已经拼接的长图全貌；蓝框表示当前视口。" : "Shows the stitched long screenshot; the blue window marks the current viewport.";
            this.SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
            headingFont = new Font("Microsoft YaHei UI", 13f * uiScale, FontStyle.Bold, GraphicsUnit.Pixel);
            hintFont = new Font("Microsoft YaHei UI", 11.5f * uiScale, FontStyle.Regular, GraphicsUnit.Pixel);
            this.Size = new Size((int)(360 * uiScale), (int)(580 * uiScale));
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= NativeMethods.WS_EX_NOACTIVATE | NativeMethods.WS_EX_TOOLWINDOW;
                return cp;
            }
        }

        public bool ExcludedFromCapture { get { return excludedFromCapture; } }
        internal bool HasPreviewForTest { get { return preview != null; } }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try { excludedFromCapture = NativeMethods.SetWindowDisplayAffinity(this.Handle, NativeMethods.WDA_EXCLUDEFROMCAPTURE); }
            catch { excludedFromCapture = false; }
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            try
            {
                if (this.Width <= 0 || this.Height <= 0) return;
                int radius = Math.Max(2, (int)(14 * uiScale));
                int d = Math.Min(radius * 2, Math.Min(this.Width, this.Height));
                using (GraphicsPath path = new GraphicsPath())
                {
                    path.AddArc(0, 0, d, d, 180, 90);
                    path.AddArc(this.Width - d, 0, d, d, 270, 90);
                    path.AddArc(this.Width - d, this.Height - d, d, d, 0, 90);
                    path.AddArc(0, this.Height - d, d, d, 90, 90);
                    path.CloseFigure();
                    Region old = this.Region;
                    this.Region = new Region(path);
                    if (old != null) old.Dispose();
                }
            }
            catch { }
        }

        public void UpdatePreview(Bitmap image, int viewTopPixels, int viewHeightPixels, int totalHeightPixels)
        {
            if (this.IsDisposed) { if (image != null) image.Dispose(); return; }
            Bitmap old = preview;
            preview = image;
            if (old != null) { try { old.Dispose(); } catch { } }
            float total = Math.Max(1f, totalHeightPixels);
            viewportTopRatio = Math.Max(0f, Math.Min(1f, (float)viewTopPixels / total));
            viewportHeightRatio = Math.Max(0.001f, Math.Min(1f, (float)viewHeightPixels / total));
            this.Invalidate();
        }

        public void PositionNear(Rectangle selectionScreen, Rectangle monitorBounds, Rectangle avoidBounds)
        {
            int margin = Math.Max(6, (int)(8 * uiScale));
            int gap = Math.Max(6, (int)(10 * uiScale));
            int w = this.Width, h = this.Height;
            int minX = monitorBounds.Left + margin, maxX = Math.Max(minX, monitorBounds.Right - w - margin);
            int minY = monitorBounds.Top + margin, maxY = Math.Max(minY, monitorBounds.Bottom - h - margin);
            int y = Clamp(selectionScreen.Top, minY, maxY);
            Rectangle[] candidates = new Rectangle[]
            {
                new Rectangle(selectionScreen.Right + gap, y, w, h),
                new Rectangle(selectionScreen.Left - gap - w, y, w, h),
                new Rectangle(Clamp(selectionScreen.Left + (selectionScreen.Width - w) / 2, minX, maxX), selectionScreen.Bottom + gap, w, h),
                new Rectangle(Clamp(selectionScreen.Left + (selectionScreen.Width - w) / 2, minX, maxX), selectionScreen.Top - gap - h, w, h),
                new Rectangle(selectionScreen.Left, Math.Max(minY, selectionScreen.Bottom + gap), w, h),
                new Rectangle(selectionScreen.Right - w, Math.Max(minY, selectionScreen.Top - gap - h), w, h)
            };
            for (int i = 0; i < candidates.Length; i++)
            {
                Rectangle c = candidates[i];
                if (!monitorBounds.Contains(c)) continue;
                if (c.IntersectsWith(selectionScreen) || (!avoidBounds.IsEmpty && c.IntersectsWith(avoidBounds))) continue;
                this.Location = c.Location;
                return;
            }
            // No free space outside the selection: try corners inside it. The helper checks
            // ExcludedFromCapture and will skip the preview if capture exclusion is unavailable.
            Rectangle[] inside = new Rectangle[]
            {
                new Rectangle(maxX, minY, w, h),
                new Rectangle(maxX, maxY, w, h),
                new Rectangle(minX, minY, w, h),
                new Rectangle(minX, maxY, w, h)
            };
            for (int i = 0; i < inside.Length; i++)
            {
                if (inside[i].IntersectsWith(avoidBounds)) continue;
                this.Location = inside[i].Location;
                return;
            }
            this.Location = new Point(maxX, minY);
        }

        private static int Clamp(int value, int min, int max)
        {
            if (max < min) return min;
            return Math.Max(min, Math.Min(max, value));
        }

        private static GraphicsPath RoundRect(Rectangle bounds, int radius)
        {
            GraphicsPath path = new GraphicsPath();
            int d = Math.Max(2, radius * 2);
            if (bounds.Width <= 0 || bounds.Height <= 0) return path;
            d = Math.Min(d, Math.Min(bounds.Width, bounds.Height));
            path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
            path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
            path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
            path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            int pad = Math.Max(8, (int)(12 * uiScale));
            int headerH = Math.Max(24, (int)(32 * uiScale));
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (SolidBrush background = new SolidBrush(UiPalette.Surface)) g.FillRectangle(background, this.ClientRectangle);
            using (GraphicsPath border = RoundRect(new Rectangle(0, 0, Math.Max(1, this.Width - 1), Math.Max(1, this.Height - 1)), Math.Max(6, (int)(14 * uiScale))))
            using (Pen borderPen = new Pen(UiPalette.SurfaceBorder, 1f)) g.DrawPath(borderPen, border);
            using (SolidBrush dot = new SolidBrush(UiPalette.PrimaryBorder)) g.FillEllipse(dot, pad, (int)(14 * uiScale), Math.Max(6, (int)(7 * uiScale)), Math.Max(6, (int)(7 * uiScale)));
            string title = chinese ? "实时预览" : "Live preview";
            string hint = chinese ? "蓝框为当前视口" : "Blue box = viewport";
            using (SolidBrush text = new SolidBrush(UiPalette.TextPrimary)) g.DrawString(title, headingFont, text, pad + (int)(16 * uiScale), (int)(6 * uiScale));
            int hintX = pad + (int)(110 * uiScale);
            Rectangle hintRect = new Rectangle(hintX, (int)(8 * uiScale), Math.Max(1, this.ClientSize.Width - hintX - pad), (int)(22 * uiScale));
            StringFormat right = new StringFormat();
            right.Alignment = StringAlignment.Far;
            right.LineAlignment = StringAlignment.Center;
            right.Trimming = StringTrimming.EllipsisCharacter;
            right.FormatFlags = StringFormatFlags.NoWrap;
            using (SolidBrush hintBrush = new SolidBrush(UiPalette.TextSecondary)) g.DrawString(hint, hintFont, hintBrush, hintRect, right);
            right.Dispose();
            Rectangle content = new Rectangle(pad, headerH, Math.Max(1, this.ClientSize.Width - pad * 2), Math.Max(1, this.ClientSize.Height - headerH - pad));
            using (SolidBrush stage = new SolidBrush(UiPalette.Stage)) g.FillRectangle(stage, content);
            using (Pen stageBorder = new Pen(UiPalette.Separator, 1f)) g.DrawRectangle(stageBorder, content.X, content.Y, content.Width - 1, content.Height - 1);
            if (preview == null)
            {
                using (SolidBrush waitingBrush = new SolidBrush(UiPalette.TextSecondary))
                using (StringFormat center = new StringFormat())
                {
                    center.Alignment = StringAlignment.Center;
                    center.LineAlignment = StringAlignment.Center;
                    g.DrawString(chinese ? "等待拼接画面…" : "Waiting for captured frames…", hintFont, waitingBrush, content, center);
                }
                return;
            }
            float fit = Math.Min((float)content.Width / preview.Width, (float)content.Height / preview.Height);
            int dw = Math.Max(1, (int)Math.Round(preview.Width * fit));
            int dh = Math.Max(1, (int)Math.Round(preview.Height * fit));
            int dx = content.Left + (content.Width - dw) / 2;
            int dy = content.Top + (content.Height - dh) / 2;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.DrawImage(preview, new Rectangle(dx, dy, dw, dh));
            float topRatio = Math.Max(0f, Math.Min(1f, viewportTopRatio));
            float heightRatio = Math.Max(0.001f, Math.Min(1f, viewportHeightRatio));
            int vy = dy + (int)Math.Round(topRatio * dh);
            int vh = Math.Max((int)(12 * uiScale), (int)Math.Round(heightRatio * dh));
            if (vh > dh) vh = dh;
            if (vy + vh > dy + dh) vy = Math.Max(dy, dy + dh - vh);
            using (SolidBrush viewFill = new SolidBrush(Color.FromArgb(42, 88, 166, 232)))
            using (Pen viewBorder = new Pen(UiPalette.PrimaryBorder, Math.Max(1.4f, 1.6f * uiScale)))
            {
                g.SmoothingMode = SmoothingMode.None;
                g.FillRectangle(viewFill, dx, vy, dw, vh);
                g.DrawRectangle(viewBorder, dx, vy, dw, vh);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (preview != null) { try { preview.Dispose(); } catch { } preview = null; }
                try { headingFont.Dispose(); } catch { }
                try { hintFont.Dispose(); } catch { }
            }
            base.Dispose(disposing);
        }
    }
}
