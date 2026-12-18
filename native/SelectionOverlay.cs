using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace DshScreenshot
{
    public sealed class SelectionOverlayForm : Form
    {
        private readonly Bitmap frozen;
        private readonly string mode;
        private readonly Action<string, Rectangle> onConfirm;
        private readonly Action onCancel;
        private readonly bool chinese;
        private bool dragging;
        private Point startPoint;
        private Point currentPoint;
        private string hint;
        private bool closingByConfirm;
        private bool cancelled;

        public SelectionOverlayForm(Rectangle monitorBounds, Bitmap frozenFrame, string captureMode, Action<string, Rectangle> confirm, Action cancel)
        {
            this.frozen = frozenFrame;
            this.mode = captureMode;
            this.onConfirm = confirm;
            this.onCancel = cancel;
            this.chinese = System.Globalization.CultureInfo.CurrentUICulture.Name.StartsWith("zh", StringComparison.OrdinalIgnoreCase);
            this.hint = chinese ? "拖动选择区域，Esc 或右键取消" : "Drag to select; Esc or right-click cancels";
            this.Text = "DSH Screenshot";
            this.AutoScaleMode = AutoScaleMode.None;
            this.FormBorderStyle = FormBorderStyle.None;
            this.StartPosition = FormStartPosition.Manual;
            this.Bounds = monitorBounds;
            this.TopMost = true;
            this.ShowInTaskbar = false;
            this.KeyPreview = true;
            this.DoubleBuffered = true;
            this.BackColor = Color.Black;
            this.Cursor = Cursors.Cross;
            this.SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
        }

        public void CloseSilently()
        {
            closingByConfirm = true;
            this.Close();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            this.Activate();
            this.Focus();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!closingByConfirm && !cancelled)
            {
                cancelled = true;
                if (onCancel != null) onCancel();
            }
            base.OnFormClosing(e);
        }

        private void CancelNow()
        {
            if (cancelled || closingByConfirm) return;
            cancelled = true;
            this.Close();
            if (onCancel != null) onCancel();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Escape) { e.Handled = true; CancelNow(); }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Right) { CancelNow(); return; }
            if (e.Button != MouseButtons.Left) return;
            dragging = true;
            startPoint = clampPoint(e.Location);
            currentPoint = startPoint;
            hint = chinese ? "松开完成选区" : "Release to capture";
            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (!dragging) return;
            currentPoint = clampPoint(e.Location);
            Invalidate();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (!dragging || e.Button != MouseButtons.Left) return;
            dragging = false;
            currentPoint = clampPoint(e.Location);
            Rectangle rect = buildSelection();
            if (rect.Width < 4 || rect.Height < 4)
            {
                hint = chinese ? "选区过小，请重新拖选" : "Selection is too small; drag again";
                Invalidate();
                return;
            }
            closingByConfirm = true;
            string chosenMode = mode;
            this.Hide();
            if (onConfirm != null) onConfirm(chosenMode, rect);
        }

        private Point clampPoint(Point p)
        {
            return new Point(Math.Max(0, Math.Min(frozen.Width - 1, p.X)), Math.Max(0, Math.Min(frozen.Height - 1, p.Y)));
        }

        private Rectangle buildSelection()
        {
            int dx = currentPoint.X - startPoint.X;
            int dy = currentPoint.Y - startPoint.Y;
            if (mode == CaptureModes.Circle)
            {
                int side = Math.Min(Math.Abs(dx), Math.Abs(dy));
                int x = dx >= 0 ? startPoint.X : startPoint.X - side;
                int y = dy >= 0 ? startPoint.Y : startPoint.Y - side;
                x = Math.Max(0, Math.Min(frozen.Width - side, x));
                y = Math.Max(0, Math.Min(frozen.Height - side, y));
                return new Rectangle(x, y, side, side);
            }
            int left = Math.Min(startPoint.X, currentPoint.X);
            int top = Math.Min(startPoint.Y, currentPoint.Y);
            int width = Math.Abs(dx);
            int height = Math.Abs(dy);
            left = Math.Max(0, Math.Min(frozen.Width - 1, left));
            top = Math.Max(0, Math.Min(frozen.Height - 1, top));
            width = Math.Min(width, frozen.Width - left);
            height = Math.Min(height, frozen.Height - top);
            return new Rectangle(left, top, width, height);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.DrawImage(frozen, new Rectangle(0, 0, this.ClientSize.Width, this.ClientSize.Height), new Rectangle(0, 0, frozen.Width, frozen.Height), GraphicsUnit.Pixel);
            using (SolidBrush dim = new SolidBrush(Color.FromArgb(118, 0, 0, 0)))
                g.FillRectangle(dim, this.ClientRectangle);
            Rectangle selection = buildSelection();
            if (dragging && selection.Width > 0 && selection.Height > 0)
            {
                using (GraphicsPath path = new GraphicsPath())
                {
                    if (mode == CaptureModes.Circle)
                    {
                        path.AddEllipse(selection);
                        g.SetClip(path, CombineMode.Replace);
                    }
                    else g.SetClip(selection, CombineMode.Replace);
                    g.DrawImage(frozen, new Rectangle(selection.X, selection.Y, selection.Width, selection.Height), selection, GraphicsUnit.Pixel);
                    g.ResetClip();
                }
                using (Pen border = new Pen(Color.FromArgb(0, 174, 255), 2f))
                {
                    if (mode == CaptureModes.Circle) g.DrawEllipse(border, selection);
                    else g.DrawRectangle(border, selection);
                }
                using (Pen guide = new Pen(Color.FromArgb(95, 255, 255, 255), 1f))
                {
                    guide.DashStyle = DashStyle.Dash;
                    g.DrawLine(guide, 0, currentPoint.Y, this.ClientSize.Width, currentPoint.Y);
                    g.DrawLine(guide, currentPoint.X, 0, currentPoint.X, this.ClientSize.Height);
                }
                string sizeText = selection.Width + " × " + selection.Height;
                DrawLabel(g, sizeText, new Point(selection.X, selection.Y > 28 ? selection.Y - 26 : selection.Y + 6));
            }
            DrawLabel(g, hint, new Point(Math.Max(12, (this.ClientSize.Width - 380) / 2), 16));
        }

        private void DrawLabel(Graphics g, string text, Point location)
        {
            using (Font font = ImageOperations.MakeFont(14f, FontStyle.Regular))
            {
                SizeF size = g.MeasureString(text, font);
                RectangleF box = new RectangleF(location.X, location.Y, size.Width + 14, size.Height + 4);
                using (SolidBrush bg = new SolidBrush(Color.FromArgb(210, 22, 24, 28))) g.FillRectangle(bg, box);
                using (SolidBrush fg = new SolidBrush(Color.White)) g.DrawString(text, font, fg, box.X + 7, box.Y + 1);
            }
        }
    }
}
