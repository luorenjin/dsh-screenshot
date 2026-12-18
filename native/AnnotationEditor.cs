using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Windows.Forms;

namespace DshScreenshot
{
    internal static class UiPalette
    {
        public static readonly Color Backdrop = Color.FromArgb(28, 30, 34);
        public static readonly Color Stage = Color.FromArgb(32, 34, 38);
        public static readonly Color Surface = Color.FromArgb(33, 37, 44);
        public static readonly Color SurfaceBorder = Color.FromArgb(66, 74, 88);
        public static readonly Color Control = Color.FromArgb(52, 56, 64);
        public static readonly Color ControlHover = Color.FromArgb(62, 69, 82);
        public static readonly Color ControlBorder = Color.FromArgb(84, 89, 99);
        public static readonly Color Separator = Color.FromArgb(64, 72, 86);
        public static readonly Color Primary = Color.FromArgb(43, 124, 211);
        public static readonly Color PrimaryHover = Color.FromArgb(36, 107, 187);
        public static readonly Color PrimaryBorder = Color.FromArgb(88, 166, 232);
        public static readonly Color TextPrimary = Color.FromArgb(232, 235, 240);
        public static readonly Color TextSecondary = Color.FromArgb(174, 182, 196);
        public static readonly Color Success = Color.FromArgb(89, 201, 152);
        public static readonly Color Warning = Color.FromArgb(244, 190, 88);
        public static readonly Color Danger = Color.FromArgb(178, 58, 62);
        public static readonly Color DangerHover = Color.FromArgb(201, 72, 76);
        public static readonly Color DangerBorder = Color.FromArgb(236, 130, 132);
    }

    public enum EditorTool { Select, Text, Rectangle, Ellipse, Arrow, Pen, Mosaic, Blur, Number }

    public sealed class EditorCanvas : Control
    {
        private readonly AnnotationEditorForm owner;
        private readonly Bitmap baseImage;
        private readonly bool circle;
        private readonly string mode;
        private readonly VScrollBar vbar;
        private readonly HScrollBar hbar;
        private Bitmap flatCache;
        private readonly SnapshotHistory history = new SnapshotHistory();
        private EditorSnapshot current { get { return history.Current; } }
        private Annotation preview;
        private Annotation selected;
        private int selectedIndex = -1;
        private bool draggingSelection;
        private bool dragStarted;
        private PointF dragStartImage;
        private bool panning;
        private Point panStartScreen;
        private float panStartOffsetX, panStartOffsetY;
        private EditorTool tool = EditorTool.Select;
        private Color color = Color.FromArgb(255, 59, 48);
        private int strokeWidth = 4;
        private int fontSize = 24;
        private float zoom = 1f;
        private bool fitWidth;
        private float offsetX, offsetY;
        private float originX, originY;
        private float maxOffsetY;
        private int availableViewH;
        private int layoutViewW;
        private int bottomReserve;
        private bool syncingScrollbars;
        private TextBox editBox;
        private Annotation editingOriginal;
        private int editingIndex = -1;
        private bool suppressEditEnd;
        private int editingFontSize = 24;
        private Color editingColor = Color.Red;
        private bool disposedCanvas;

        public EditorCanvas(AnnotationEditorForm ownerForm, Bitmap baseBitmap, bool isCircle, string captureMode)
        {
            owner = ownerForm;
            baseImage = baseBitmap;
            circle = isCircle;
            mode = captureMode;
            this.SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Selectable, true);
            this.BackColor = UiPalette.Stage;
            this.TabStop = true;
            vbar = new VScrollBar();
            vbar.Dock = DockStyle.Right;
            vbar.Visible = false;
            vbar.ValueChanged += delegate { if (syncingScrollbars) return; CommitTextEditing(); offsetY = vbar.Value; Invalidate(); };
            hbar = new HScrollBar();
            hbar.Dock = DockStyle.Bottom;
            hbar.Visible = false;
            hbar.ValueChanged += delegate { if (syncingScrollbars) return; CommitTextEditing(); offsetX = hbar.Value; Invalidate(); };
            this.Controls.Add(vbar);
            this.Controls.Add(hbar);
            flatCache = baseImage.Clone(new Rectangle(0, 0, baseImage.Width, baseImage.Height), PixelFormat.Format32bppArgb);
            if (mode == CaptureModes.Long)
            {
                fitWidth = true;
            }
            this.Resize += delegate { UpdateLayout(); Invalidate(); };
            this.MouseEnter += delegate { if (editBox == null && !this.Focused) this.Focus(); };
        }

        public bool IsEditingText { get { return editBox != null; } }
        public EditorTool Tool { get { return tool; } }
        public int StrokeWidth { get { return strokeWidth; } }
        public int FontSizeSetting { get { return fontSize; } }
        public Color CurrentColor { get { return color; } }
        public EditorSnapshot CurrentSnapshot { get { return current; } }
        public bool CanUndo { get { return history.CanUndo; } }
        public bool CanRedo { get { return history.CanRedo; } }
        public bool CanClear { get { return current.Items.Count > 0; } }
        public bool HasSelection { get { return selected != null; } }
        public float Zoom { get { return zoom; } }
        public bool IsLong { get { return mode == CaptureModes.Long; } }

        public RectangleF GetImageDisplayBounds()
        {
            if (this.IsDisposed) return RectangleF.Empty;
            UpdateLayout();
            return new RectangleF(originX, originY, baseImage.Width * zoom, baseImage.Height * zoom);
        }

        public void SetTool(EditorTool next)
        {
            CommitTextEditing();
            tool = next;
            if (tool != EditorTool.Select)
            {
                selected = null; selectedIndex = -1;
                RebuildCache();
            }
            this.Cursor = tool == EditorTool.Select ? Cursors.Default : (tool == EditorTool.Text ? Cursors.IBeam : Cursors.Cross);
            Invalidate();
            owner.UpdateActionState();
        }

        public void SetColor(Color next)
        {
            CommitTextEditing();
            color = next;
            if (selected != null && (selected.Kind == AnnotationKind.Text || selected.Kind == AnnotationKind.Number))
            {
                Annotation changed = selected.Clone();
                changed.Color = next;
                ReplaceSelected(changed);
            }
        }

        public void SetStrokeWidth(int next)
        {
            CommitTextEditing();
            strokeWidth = Math.Max(1, next);
            if (selected != null && selected.Kind != AnnotationKind.Text && selected.Kind != AnnotationKind.Number)
            {
                Annotation changed = selected.Clone();
                changed.StrokeWidth = strokeWidth;
                ReplaceSelected(changed);
            }
        }

        public void SetFontSize(int next)
        {
            fontSize = Math.Max(14, Math.Min(72, next));
        }

        private void ReplaceSelected(Annotation replacement)
        {
            if (selectedIndex < 0 || selectedIndex >= current.Items.Count) return;
            EditorSnapshot next = current.Clone();
            next.Items[selectedIndex] = replacement.Clone();
            selected = next.Items[selectedIndex];
            Commit(next);
        }

        public void ZoomFitWidth()
        {
            CommitTextEditing();
            fitWidth = true;
            UpdateLayout();
            Invalidate();
            owner.UpdateActionState();
        }

        public void ZoomTo100()
        {
            CommitTextEditing();
            fitWidth = false;
            zoom = 1f;
            offsetX = 0; offsetY = 0;
            UpdateLayout();
            Invalidate();
            owner.UpdateActionState();
        }

        public void ZoomBy(float factor)
        {
            CommitTextEditing();
            fitWidth = false;
            zoom = Math.Max(0.1f, Math.Min(4f, zoom * factor));
            UpdateLayout();
            Invalidate();
            owner.UpdateActionState();
        }

        public void SetBottomReserve(int pixels)
        {
            int next = Math.Max(0, pixels);
            if (bottomReserve == next) return;
            bottomReserve = next;
            UpdateLayout();
            Invalidate();
        }

        public void GetViewportMetrics(out float top, out float visible, out float total)
        {
            UpdateLayout();
            top = offsetY;
            visible = Math.Min((float)baseImage.Height, (float)availableViewH / zoom);
            total = baseImage.Height;
        }

        public void ScrollToFraction(float fraction)
        {
            CommitTextEditing();
            UpdateLayout();
            float f = Math.Max(0f, Math.Min(1f, fraction));
            offsetY = maxOffsetY * f;
            UpdateLayout();
            Invalidate();
            owner.UpdateActionState();
        }

        public void ScrollToStart() { ScrollToFraction(0f); }
        public void ScrollToEnd() { ScrollToFraction(1f); }

        public void ScrollByViewport(float viewportFraction)
        {
            CommitTextEditing();
            UpdateLayout();
            float delta = viewportFraction * (float)availableViewH / zoom;
            offsetY = Math.Max(0f, Math.Min(maxOffsetY, offsetY + delta));
            UpdateLayout();
            Invalidate();
            owner.UpdateActionState();
        }

        public void UpdateLayout()
        {
            int viewW = Math.Max(1, this.ClientSize.Width - (vbar.Visible ? vbar.Width : 0));
            int rawViewH = Math.Max(1, this.ClientSize.Height - (hbar.Visible ? hbar.Height : 0));
            if (fitWidth)
            {
                zoom = Math.Max(0.05f, Math.Min(1f, (float)viewW / (float)Math.Max(1, baseImage.Width)));
            }
            float scaledW = baseImage.Width * zoom;
            float scaledH = baseImage.Height * zoom;
            int reserved = Math.Max(0, Math.Min(Math.Max(0, rawViewH - 80), bottomReserve));
            vbar.Visible = scaledH > (rawViewH - reserved) + 0.5f;
            hbar.Visible = scaledW > viewW + 0.5f;
            viewW = Math.Max(1, this.ClientSize.Width - (vbar.Visible ? vbar.Width : 0));
            rawViewH = Math.Max(1, this.ClientSize.Height - (hbar.Visible ? hbar.Height : 0));
            reserved = Math.Max(0, Math.Min(Math.Max(0, rawViewH - 80), bottomReserve));
            int viewH = Math.Max(1, rawViewH - reserved);
            float maxOffsetX = Math.Max(0f, baseImage.Width - viewW / zoom);
            maxOffsetY = Math.Max(0f, baseImage.Height - (float)viewH / zoom);
            offsetX = Math.Max(0f, Math.Min(maxOffsetX, offsetX));
            offsetY = Math.Max(0f, Math.Min(maxOffsetY, offsetY));
            availableViewH = viewH;
            layoutViewW = viewW;
            syncingScrollbars = true;
            vbar.Minimum = 0;
            vbar.Maximum = (int)Math.Ceiling(maxOffsetY) + (int)Math.Ceiling(viewH / zoom);
            vbar.LargeChange = Math.Max(1, (int)Math.Ceiling(viewH / zoom));
            vbar.SmallChange = Math.Max(1, (int)Math.Ceiling(40 / zoom));
            vbar.Value = (int)Math.Min(vbar.Maximum, Math.Round(offsetY));
            hbar.Minimum = 0;
            hbar.Maximum = (int)Math.Ceiling(maxOffsetX) + (int)Math.Ceiling(viewW / zoom);
            hbar.LargeChange = Math.Max(1, (int)Math.Ceiling(viewW / zoom));
            hbar.SmallChange = Math.Max(1, (int)Math.Ceiling(40 / zoom));
            hbar.Value = (int)Math.Min(hbar.Maximum, Math.Round(offsetX));
            syncingScrollbars = false;
            if (scaledW <= viewW) originX = (viewW - scaledW) / 2f;
            else originX = -offsetX * zoom;
            if (scaledH <= viewH) originY = reserved + (viewH - scaledH) / 2f;
            else originY = -offsetY * zoom;
            if (editBox != null) PositionEditBox();
        }

        private PointF ToImage(Point p)
        {
            return new PointF((p.X - originX) / zoom, (p.Y - originY) / zoom);
        }

        private PointF ToView(PointF p)
        {
            return new PointF(originX + p.X * zoom, originY + p.Y * zoom);
        }

        private bool InImage(PointF p)
        {
            return p.X >= 0 && p.Y >= 0 && p.X <= baseImage.Width && p.Y <= baseImage.Height;
        }

        private void RebuildCache()
        {
            RebuildCacheSkipping(null);
        }

        private void RebuildCacheSkipping(Annotation skip)
        {
            List<Annotation> items = current.Items;
            if (skip != null)
            {
                items = new List<Annotation>();
                for (int i = 0; i < current.Items.Count; i++)
                {
                    if (!Object.ReferenceEquals(current.Items[i], skip)) items.Add(current.Items[i]);
                }
            }
            string code, message;
            Bitmap next = ImageOperations.Flatten(baseImage, items, circle, out code, out message);
            if (next != null)
            {
                if (flatCache != null) flatCache.Dispose();
                flatCache = next;
            }
        }

        private void Commit(EditorSnapshot next)
        {
            history.Commit(next);
            preview = null;
            draggingSelection = false;
            dragStarted = false;
            RebuildCache();
            if (selected != null) selected = null;
            selectedIndex = -1;
            this.Invalidate();
            owner.UpdateActionState();
        }

        public void Undo()
        {
            CommitTextEditing();
            if (!history.Undo()) return;
            preview = null; draggingSelection = false; dragStarted = false;
            selected = null; selectedIndex = -1;
            RebuildCache();
            this.Invalidate();
            owner.UpdateActionState();
        }

        public void Redo()
        {
            CommitTextEditing();
            if (!history.Redo()) return;
            preview = null; draggingSelection = false; dragStarted = false;
            selected = null; selectedIndex = -1;
            RebuildCache();
            this.Invalidate();
            owner.UpdateActionState();
        }

        public void ClearAll()
        {
            CommitTextEditing();
            if (current.Items.Count == 0) return;
            EditorSnapshot next = new EditorSnapshot();
            next.NextNumber = 1;
            Commit(next);
        }

        private int HitAnnotation(PointF point)
        {
            for (int i = current.Items.Count - 1; i >= 0; i--)
            {
                Annotation item = current.Items[i];
                if (item.Kind != AnnotationKind.Text && item.Kind != AnnotationKind.Number) continue;
                if (ImageOperations.HitTest(item, point)) return i;
            }
            return -1;
        }

        public void DeleteSelected()
        {
            CommitTextEditing();
            if (selectedIndex < 0 || selectedIndex >= current.Items.Count) return;
            EditorSnapshot next = current.Clone();
            next.Items.RemoveAt(selectedIndex);
            Commit(next);
        }

        public void EditSelected()
        {
            CommitTextEditing();
            if (selectedIndex >= 0 && selectedIndex < current.Items.Count && current.Items[selectedIndex].Kind == AnnotationKind.Text)
                BeginTextEdit(selectedIndex);
        }

        public void HandleWheel(int delta, Keys modifiers, Point anchor)
        {
            if (editBox != null) CommitTextEditing();
            UpdateLayout();
            float step = -(delta / 120f) * 96f / zoom;
            if ((modifiers & Keys.Shift) == Keys.Shift)
            {
                offsetX += step;
            }
            else if ((modifiers & Keys.Control) == Keys.Control)
            {
                float anchorX = Math.Max(0f, Math.Min((float)layoutViewW, anchor.X));
                float anchorY = Math.Max(0f, Math.Min((float)availableViewH, anchor.Y));
                float oldZoom = zoom;
                float imageX = (anchorX - originX) / oldZoom;
                float imageY = (anchorY - originY) / oldZoom;
                fitWidth = false;
                zoom = Math.Max(0.1f, Math.Min(4f, zoom * (delta > 0 ? 1.1f : 0.9f)));
                UpdateLayout();
                if (baseImage.Width * zoom > layoutViewW) offsetX = imageX - anchorX / zoom;
                if (baseImage.Height * zoom > availableViewH) offsetY = imageY - anchorY / zoom;
            }
            else offsetY += step;
            UpdateLayout();
            Invalidate();
            owner.UpdateActionState();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (editBox != null)
            {
                CommitTextEditing();
            }
            this.Focus();
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Middle)
            {
                panning = true;
                panStartScreen = e.Location;
                panStartOffsetX = offsetX; panStartOffsetY = offsetY;
                this.Cursor = Cursors.SizeAll;
                return;
            }
            if (e.Button != MouseButtons.Left) return;
            PointF p = ToImage(e.Location);
            if (!InImage(p)) return;
            if (tool == EditorTool.Select)
            {
                int hit = HitAnnotation(p);
                if (hit >= 0)
                {
                    selectedIndex = hit;
                    selected = current.Items[hit];
                    draggingSelection = true;
                    dragStarted = false;
                    dragStartImage = p;
                    preview = null;
                    Invalidate();
                }
                else
                {
                    selected = null; selectedIndex = -1;
                    RebuildCache();
                    Invalidate();
                }
                owner.UpdateActionState();
                return;
            }
            if (tool == EditorTool.Text)
            {
                int hit = HitAnnotation(p);
                if (hit >= 0 && current.Items[hit].Kind == AnnotationKind.Text)
                {
                    selectedIndex = hit; selected = current.Items[hit];
                    BeginTextEdit(hit);
                }
                else
                {
                    BeginNewText(p.X, p.Y);
                }
                return;
            }
            if (tool == EditorTool.Number)
            {
                Annotation number = new Annotation();
                number.Kind = AnnotationKind.Number;
                number.X = p.X; number.Y = p.Y;
                number.Color = color;
                number.StrokeWidth = strokeWidth;
                number.Radius = Math.Max(13f, 9f + fontSize * 0.25f);
                number.Number = current.NextNumber;
                EditorSnapshot next = current.Clone();
                next.NextNumber = current.NextNumber + 1;
                next.Items.Add(number);
                Commit(next);
                return;
            }
            Annotation draft = new Annotation();
            draft.Color = color;
            draft.StrokeWidth = strokeWidth;
            draft.FontSize = fontSize;
            if (tool == EditorTool.Rectangle) draft.Kind = AnnotationKind.Rectangle;
            else if (tool == EditorTool.Ellipse) draft.Kind = AnnotationKind.Ellipse;
            else if (tool == EditorTool.Arrow) draft.Kind = AnnotationKind.Arrow;
            else if (tool == EditorTool.Pen) draft.Kind = AnnotationKind.Pen;
            else if (tool == EditorTool.Mosaic) draft.Kind = AnnotationKind.Mosaic;
            else if (tool == EditorTool.Blur) draft.Kind = AnnotationKind.Blur;
            draft.X = p.X; draft.Y = p.Y;
            if (draft.Kind == AnnotationKind.Arrow) { draft.EndX = p.X; draft.EndY = p.Y; }
            if (draft.Kind == AnnotationKind.Pen) { draft.Points = new List<PointF>(); draft.Points.Add(p); }
            preview = draft;
            draggingSelection = false;
            dragStartImage = p;
            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (panning)
            {
                offsetX = panStartOffsetX - (e.X - panStartScreen.X) / zoom;
                offsetY = panStartOffsetY - (e.Y - panStartScreen.Y) / zoom;
                UpdateLayout();
                Invalidate();
                return;
            }
            if (draggingSelection && selected != null)
            {
                if ((e.Button & MouseButtons.Left) == 0) return;
                PointF p = ToImage(e.Location);
                float dx = p.X - dragStartImage.X, dy = p.Y - dragStartImage.Y;
                if (!dragStarted)
                {
                    if (Math.Abs(dx) + Math.Abs(dy) <= 1.5f / zoom) return;
                    dragStarted = true;
                    RebuildCacheSkipping(selected);
                }
                preview = selected.Clone();
                preview.X += dx; preview.Y += dy;
                if (preview.Kind == AnnotationKind.Arrow) { preview.EndX += dx; preview.EndY += dy; }
                if (preview.Kind == AnnotationKind.Pen && preview.Points != null)
                {
                    for (int i = 0; i < preview.Points.Count; i++) preview.Points[i] = new PointF(preview.Points[i].X + dx, preview.Points[i].Y + dy);
                }
                Invalidate();
                return;
            }
            if (preview != null && e.Button == MouseButtons.Left)
            {
                PointF p = ToImage(e.Location);
                if (preview.Kind == AnnotationKind.Arrow)
                {
                    preview.EndX = p.X; preview.EndY = p.Y;
                }
                else if (preview.Kind == AnnotationKind.Pen)
                {
                    PointF last = preview.Points[preview.Points.Count - 1];
                    if (Math.Abs(last.X - p.X) + Math.Abs(last.Y - p.Y) >= 1.2f / zoom) preview.Points.Add(p);
                }
                else
                {
                    preview.W = p.X - preview.X;
                    preview.H = p.Y - preview.Y;
                }
                Invalidate();
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button == MouseButtons.Middle && panning)
            {
                panning = false;
                this.Cursor = tool == EditorTool.Select ? Cursors.Default : Cursors.Cross;
                return;
            }
            if (draggingSelection)
            {
                draggingSelection = false;
                bool moved = dragStarted && preview != null;
                dragStarted = false;
                PointF p = ToImage(e.Location);
                float dx = p.X - dragStartImage.X, dy = p.Y - dragStartImage.Y;
                if (moved && Math.Abs(dx) + Math.Abs(dy) > 1.5f / zoom && selectedIndex >= 0)
                {
                    EditorSnapshot next = current.Clone();
                    next.Items[selectedIndex] = preview.Clone();
                    preview = null;
                    Commit(next);
                }
                else
                {
                    preview = null;
                    RebuildCache();
                    Invalidate();
                }
                return;
            }
            if (preview != null)
            {
                Annotation finished = preview;
                preview = null;
                bool keep = true;
                if (finished.Kind == AnnotationKind.Rectangle || finished.Kind == AnnotationKind.Ellipse || finished.Kind == AnnotationKind.Mosaic || finished.Kind == AnnotationKind.Blur)
                {
                    float x = Math.Min(finished.X, finished.X + finished.W);
                    float y = Math.Min(finished.Y, finished.Y + finished.H);
                    float w = Math.Abs(finished.W), h = Math.Abs(finished.H);
                    finished.X = x; finished.Y = y; finished.W = w; finished.H = h;
                    if (w < 3 || h < 3) keep = false;
                }
                else if (finished.Kind == AnnotationKind.Arrow)
                {
                    if (Math.Abs(finished.EndX - finished.X) + Math.Abs(finished.EndY - finished.Y) < 3) keep = false;
                }
                else if (finished.Kind == AnnotationKind.Pen)
                {
                    if (finished.Points == null || finished.Points.Count < 2) keep = false;
                }
                if (keep)
                {
                    EditorSnapshot next = current.Clone();
                    next.Items.Add(finished);
                    Commit(next);
                }
                else Invalidate();
            }
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            if (tool != EditorTool.Select || e.Button != MouseButtons.Left) return;
            PointF p = ToImage(e.Location);
            int hit = HitAnnotation(p);
            if (hit >= 0 && current.Items[hit].Kind == AnnotationKind.Text)
            {
                selectedIndex = hit; selected = current.Items[hit];
                BeginTextEdit(hit);
                owner.UpdateActionState();
            }
        }

        private void BeginNewText(float imageX, float imageY)
        {
            editingOriginal = null;
            editingIndex = -1;
            editingFontSize = fontSize;
            editingColor = color;
            ShowEditBox("", imageX, imageY, fontSize, color);
        }

        private void BeginTextEdit(int index)
        {
            Annotation item = current.Items[index];
            editingOriginal = item;
            editingIndex = index;
            editingFontSize = item.FontSize;
            editingColor = item.Color;
            RebuildCacheSkipping(item);
            ShowEditBox(item.Text, item.X, item.Y, item.FontSize, item.Color);
            Invalidate();
        }

        private void ShowEditBox(string text, float imageX, float imageY, int pixelFont, Color textColor)
        {
            RemoveEditBoxOnly();
            editBox = new TextBox();
            editBox.Multiline = true;
            editBox.AcceptsReturn = true;
            editBox.WordWrap = false;
            editBox.BorderStyle = BorderStyle.FixedSingle;
            editBox.ScrollBars = ScrollBars.None;
            editBox.BackColor = Color.FromArgb(248, 249, 250);
            editBox.ForeColor = Color.Black;
            editBox.Font = ImageOperations.MakeFont(Math.Max(10f, pixelFont * zoom), FontStyle.Regular);
            editBox.Text = text;
            editBox.KeyDown += delegate(object sender, KeyEventArgs ke)
            {
                if (ke.KeyCode == Keys.Escape)
                {
                    ke.SuppressKeyPress = true;
                    CommitTextEditing();
                }
                else if (ke.KeyCode == Keys.Enter && ke.Control)
                {
                    ke.SuppressKeyPress = true;
                    CommitTextEditing();
                }
            };
            editBox.LostFocus += delegate { if (!suppressEditEnd) CommitTextEditing(); };
            editBox.Tag = new float[] { imageX, imageY };
            this.Controls.Add(editBox);
            editBox.BringToFront();
            PositionEditBox();
            editBox.Focus();
            editBox.SelectionStart = editBox.TextLength;
            if (text.Length > 0) editBox.SelectAll();
        }

        private void PositionEditBox()
        {
            if (editBox == null) return;
            float[] anchor = (float[])editBox.Tag;
            PointF view = ToView(new PointF(anchor[0], anchor[1]));
            SizeF measured = TextRenderer.MeasureText(editBox.Text.Length == 0 ? "M" : editBox.Text, editBox.Font, new Size(600, 400), TextFormatFlags.NoPadding);
            int width = Math.Max(140, Math.Min(700, (int)(measured.Width + 24)));
            int lines = Math.Max(1, editBox.Lines.Length);
            int height = Math.Max((int)(editBox.Font.Height * 1.5f), (int)(editBox.Font.Height * 1.35f * lines + 10));
            if (height > 260) height = 260;
            editBox.SetBounds((int)Math.Round(view.X), (int)Math.Round(view.Y), width, height);
        }

        private void RemoveEditBoxOnly()
        {
            if (editBox == null) return;
            suppressEditEnd = true;
            TextBox box = editBox;
            editBox = null;
            this.Controls.Remove(box);
            box.Dispose();
            suppressEditEnd = false;
        }

        public void CommitTextEditing()
        {
            if (editBox == null) return;
            string text = editBox.Text;
            float[] anchor = (float[])editBox.Tag;
            int size = editingFontSize;
            Color textColor = editingColor;
            int index = editingIndex;
            Annotation original = editingOriginal;
            bool existing = original != null && index >= 0 && index < current.Items.Count;
            RemoveEditBoxOnly();
            editingOriginal = null;
            editingIndex = -1;
            if (text.Trim().Length == 0)
            {
                if (existing)
                {
                    EditorSnapshot removed = current.Clone();
                    removed.Items.RemoveAt(index);
                    Commit(removed);
                }
                else
                {
                    RebuildCache();
                    Invalidate();
                }
                return;
            }
            if (existing && original.Text == text)
            {
                RebuildCache();
                Invalidate();
                return;
            }
            SizeF measured = ImageOperations.MeasureText(text, size);
            Annotation item = new Annotation();
            item.Kind = AnnotationKind.Text;
            item.X = anchor[0]; item.Y = anchor[1];
            item.Text = text; item.FontSize = size; item.Color = textColor;
            item.StrokeWidth = strokeWidth;
            item.W = measured.Width; item.H = measured.Height;
            EditorSnapshot next = current.Clone();
            if (existing) next.Items[index] = item;
            else next.Items.Add(item);
            selected = null; selectedIndex = -1;
            Commit(next);
            owner.UpdateActionState();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(this.BackColor);
            UpdateLayout();
            int viewW = Math.Max(1, this.ClientSize.Width - (vbar.Visible ? vbar.Width : 0));
            int viewH = Math.Max(1, this.ClientSize.Height - (hbar.Visible ? hbar.Height : 0));
            float srcX = Math.Max(0f, -originX / zoom);
            float srcY = Math.Max(0f, -originY / zoom);
            float srcRight = Math.Min(baseImage.Width, (viewW - originX) / zoom);
            float srcBottom = Math.Min(baseImage.Height, (viewH - originY) / zoom);
            if (srcRight > srcX && srcBottom > srcY)
            {
                RectangleF src = new RectangleF(srcX, srcY, srcRight - srcX, srcBottom - srcY);
                RectangleF dst = new RectangleF(originX + src.X * zoom, originY + src.Y * zoom, src.Width * zoom, src.Height * zoom);
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                g.CompositingMode = CompositingMode.SourceCopy;
                g.DrawImage(flatCache, dst, src, GraphicsUnit.Pixel);
                g.CompositingMode = CompositingMode.SourceOver;
            }
            if (preview != null)
            {
                GraphicsState state = g.Save();
                g.TranslateTransform(originX, originY);
                g.ScaleTransform(zoom, zoom);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                if (circle) ImageOperations.ApplyCircleClip(g, baseImage.Width, baseImage.Height);
                if (preview.Kind == AnnotationKind.Mosaic || preview.Kind == AnnotationKind.Blur)
                {
                    RectangleF b = ImageOperations.AnnotationBounds(preview);
                    using (SolidBrush fill = new SolidBrush(Color.FromArgb(55, 0, 140, 255)))
                    using (Pen border = new Pen(Color.FromArgb(220, 0, 170, 255), Math.Max(1f, 2f / zoom)))
                    {
                        g.FillRectangle(fill, b);
                        border.DashStyle = DashStyle.Dash;
                        g.DrawRectangle(border, b.X, b.Y, b.Width, b.Height);
                    }
                }
                else ImageOperations.DrawVectorAnnotation(g, preview);
                g.Restore(state);
            }
            if (selected != null && preview == null && !draggingSelection)
            {
                RectangleF b = ImageOperations.AnnotationBounds(selected);
                PointF topLeft = ToView(new PointF(b.X, b.Y));
                using (Pen selPen = new Pen(Color.FromArgb(0, 174, 255), 1.5f))
                {
                    selPen.DashStyle = DashStyle.Dash;
                    g.DrawRectangle(selPen, topLeft.X - 2, topLeft.Y - 2, b.Width * zoom + 4, b.Height * zoom + 4);
                }
            }
            owner.RefreshLongNavigator();
        }

        public Bitmap BuildFinal(out string errorCode, out string errorMessage)
        {
            CommitTextEditing();
            return ImageOperations.Flatten(baseImage, current.Items, circle, out errorCode, out errorMessage);
        }

        protected override void Dispose(bool disposing)
        {
            if (!disposedCanvas && disposing)
            {
                disposedCanvas = true;
                if (editBox != null) { suppressEditEnd = true; RemoveEditBoxOnly(); }
                if (flatCache != null) { flatCache.Dispose(); flatCache = null; }
            }
            base.Dispose(disposing);
        }
    }

    /// <summary>A row of controls that wraps into centered lines inside its available width.</summary>
    public sealed class CenteredFlowPanel : Panel
    {
        public CenteredFlowPanel()
        {
            this.SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
        }

        protected override void OnLayout(LayoutEventArgs levent)
        {
            base.OnLayout(levent);
            int width = Math.Max(1, this.ClientSize.Width);
            List<Control> children = new List<Control>();
            foreach (Control c in this.Controls) if (c.Visible) children.Add(c);
            if (children.Count == 0) { if (this.Height != 0) this.Height = 0; return; }
            Dictionary<Control, Size> sizes = new Dictionary<Control, Size>();
            for (int i = 0; i < children.Count; i++)
            {
                Control c = children[i];
                sizes[c] = c.AutoSize ? c.GetPreferredSize(new Size(width, 0)) : c.Size;
            }
            List<List<Control>> lines = new List<List<Control>>();
            List<Control> line = new List<Control>();
            int lineWidth = 0;
            for (int i = 0; i < children.Count; i++)
            {
                Control c = children[i];
                int itemWidth = sizes[c].Width + c.Margin.Horizontal;
                if (line.Count > 0 && lineWidth + itemWidth > width)
                {
                    lines.Add(line);
                    line = new List<Control>();
                    lineWidth = 0;
                }
                line.Add(c);
                lineWidth += itemWidth;
            }
            if (line.Count > 0) lines.Add(line);
            int y = 0;
            for (int li = 0; li < lines.Count; li++)
            {
                List<Control> currentLine = lines[li];
                int totalWidth = 0;
                int lineHeight = 0;
                for (int ci = 0; ci < currentLine.Count; ci++)
                {
                    Control c = currentLine[ci];
                    totalWidth += sizes[c].Width + c.Margin.Horizontal;
                    lineHeight = Math.Max(lineHeight, sizes[c].Height + c.Margin.Vertical);
                }
                int x = Math.Max(0, (width - totalWidth) / 2);
                for (int ci = 0; ci < currentLine.Count; ci++)
                {
                    Control c = currentLine[ci];
                    c.Location = new Point(x + c.Margin.Left, y + c.Margin.Top);
                    x += sizes[c].Width + c.Margin.Horizontal;
                }
                y += lineHeight;
            }
            if (this.Height != y) this.Height = y;
        }
    }

    /// <summary>A dark elevated command surface with rounded corners and a quiet 1px border.</summary>
    public sealed class RoundedPanel : Panel
    {
        public int CornerRadius = 14;
        public Color BorderColor = Color.FromArgb(64, 71, 84);

        public RoundedPanel()
        {
            this.SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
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

        public void UpdateSurface()
        {
            using (GraphicsPath path = RoundRect(new Rectangle(0, 0, Math.Max(1, this.Width), Math.Max(1, this.Height)), CornerRadius))
            {
                Region old = this.Region;
                this.Region = new Region(path);
                if (old != null) old.Dispose();
            }
            this.Invalidate();
        }

        protected override void OnResize(EventArgs eventargs)
        {
            base.OnResize(eventargs);
            UpdateSurface();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (this.Width <= 2 || this.Height <= 2) return;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath path = RoundRect(new Rectangle(0, 0, this.Width - 1, this.Height - 1), CornerRadius))
            using (Pen pen = new Pen(BorderColor, 1f))
                e.Graphics.DrawPath(pen, path);
        }
    }

    /// <summary>
    /// Compact overview rail for long screenshots. The shaded window is draggable and keyboard
    /// operable so the full stitched image can be inspected without hunting with the scrollbar.
    /// </summary>
    public sealed class LongNavigator : Control
    {
        private readonly EditorCanvas canvas;
        private readonly Bitmap thumbnail;
        private readonly float uiScale;
        private bool dragging;
        private RectangleF thumbRect;
        private float knobHeight;

        public LongNavigator(EditorCanvas canvas, Bitmap source, float uiScale, bool chinese)
        {
            this.canvas = canvas;
            this.uiScale = uiScale;
            this.SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Selectable | ControlStyles.ResizeRedraw, true);
            this.BackColor = UiPalette.Surface;
            this.TabStop = true;
            this.Cursor = Cursors.Hand;
            this.AccessibleRole = AccessibleRole.Slider;
            this.AccessibleName = chinese ? "长图缩略导航" : "Long screenshot overview";
            this.AccessibleDescription = chinese ? "拖动阴影窗口或使用方向键查看长图任意位置" : "Drag the shaded window or use arrow keys to move through the long screenshot";
            int maxThumbW = Math.Max(24, (int)(54 * uiScale));
            int maxThumbH = Math.Max(240, (int)(900 * uiScale));
            double ratio = Math.Min((double)maxThumbW / Math.Max(1, source.Width), (double)maxThumbH / Math.Max(1, source.Height));
            if (ratio > 1.0) ratio = 1.0;
            int tw = Math.Max(1, (int)Math.Round(source.Width * ratio));
            int th = Math.Max(1, (int)Math.Round(source.Height * ratio));
            thumbnail = new Bitmap(tw, th, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(thumbnail))
            {
                g.CompositingMode = CompositingMode.SourceCopy;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.DrawImage(source, new Rectangle(0, 0, tw, th), new Rectangle(0, 0, source.Width, source.Height), GraphicsUnit.Pixel);
            }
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
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int radius = Math.Max(6, (int)(12 * uiScale));
            using (GraphicsPath path = RoundRect(new Rectangle(0, 0, Math.Max(1, this.Width - 1), Math.Max(1, this.Height - 1)), radius))
            using (SolidBrush background = new SolidBrush(UiPalette.Surface))
            using (Pen border = new Pen(Focused ? UiPalette.PrimaryBorder : UiPalette.SurfaceBorder, Focused ? 1.6f : 1f))
            {
                g.FillPath(background, path);
                g.DrawPath(border, path);
            }
            if (thumbnail == null) return;
            int pad = Math.Max(6, (int)(9 * uiScale));
            Rectangle area = new Rectangle(pad, pad, Math.Max(1, this.Width - pad * 2), Math.Max(1, this.Height - pad * 2));
            float fit = Math.Min((float)area.Width / thumbnail.Width, (float)area.Height / thumbnail.Height);
            float dw = Math.Max(1f, thumbnail.Width * fit);
            float dh = Math.Max(1f, thumbnail.Height * fit);
            float dx = area.Left + (area.Width - dw) / 2f;
            float dy = area.Top + (area.Height - dh) / 2f;
            thumbRect = new RectangleF(dx, dy, dw, dh);
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.DrawImage(thumbnail, thumbRect);
            float top, visible, total;
            canvas.GetViewportMetrics(out top, out visible, out total);
            if (total <= 0f) return;
            float ratio = Math.Max(0.001f, Math.Min(1f, visible / total));
            knobHeight = Math.Min(dh, Math.Max((float)(16 * uiScale), dh * ratio));
            float travel = Math.Max(0f, total - visible);
            float topRatio = travel > 0f ? Math.Max(0f, Math.Min(1f, top / travel)) : 0f;
            float knobY = dy + (dh - knobHeight) * topRatio;
            RectangleF knob = new RectangleF(dx - 1f, knobY, dw + 2f, knobHeight);
            using (SolidBrush fill = new SolidBrush(Color.FromArgb(76, 88, 166, 232)))
            using (Pen outline = new Pen(UiPalette.PrimaryBorder, Math.Max(1.5f, 1.7f * uiScale)))
            {
                g.FillRectangle(fill, knob);
                g.DrawRectangle(outline, knob.X, knob.Y, knob.Width, knob.Height);
            }
            if (Focused) ControlPaint.DrawFocusRectangle(g, new Rectangle(2, 2, Math.Max(1, this.Width - 5), Math.Max(1, this.Height - 5)), UiPalette.TextPrimary, UiPalette.Surface);
        }

        private void ScrollFromPointer(int y)
        {
            if (thumbRect.Height <= 0f) return;
            float travel = Math.Max(1f, thumbRect.Height - knobHeight);
            float fraction = (y - knobHeight / 2f - thumbRect.Top) / travel;
            canvas.ScrollToFraction(fraction);
            this.Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            dragging = true;
            this.Focus();
            this.Capture = true;
            ScrollFromPointer(e.Y);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (dragging) ScrollFromPointer(e.Y);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button == MouseButtons.Left) { dragging = false; this.Capture = false; }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            canvas.ScrollByViewport(-(e.Delta / 120f) * 0.2f);
            this.Invalidate();
        }

        protected override bool IsInputKey(Keys keyData)
        {
            Keys code = keyData & Keys.KeyCode;
            if (code == Keys.Up || code == Keys.Down || code == Keys.PageUp || code == Keys.PageDown || code == Keys.Home || code == Keys.End) return true;
            return base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Home) { canvas.ScrollToStart(); e.Handled = true; }
            else if (e.KeyCode == Keys.End) { canvas.ScrollToEnd(); e.Handled = true; }
            else if (e.KeyCode == Keys.PageUp) { canvas.ScrollByViewport(-0.9f); e.Handled = true; }
            else if (e.KeyCode == Keys.PageDown) { canvas.ScrollByViewport(0.9f); e.Handled = true; }
            else if (e.KeyCode == Keys.Up) { canvas.ScrollByViewport(-0.15f); e.Handled = true; }
            else if (e.KeyCode == Keys.Down) { canvas.ScrollByViewport(0.15f); e.Handled = true; }
            if (e.Handled) this.Invalidate();
        }

        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); this.Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); this.Invalidate(); }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { try { thumbnail.Dispose(); } catch { } }
            base.Dispose(disposing);
        }
    }

    public sealed class AnnotationEditorForm : Form
    {
        private readonly EditorCanvas canvas;
        private readonly Bitmap baseBitmap;
        private readonly bool circle;
        private readonly string mode;
        private readonly bool chinese;
        private readonly ToolTip toolTip = new ToolTip();
        private readonly Dictionary<EditorTool, Button> toolButtons = new Dictionary<EditorTool, Button>();
        private readonly List<Button> colorButtons = new List<Button>();
        private readonly List<Button> thicknessButtons = new List<Button>();
        private readonly Button undoButton;
        private readonly Button redoButton;
        private readonly Button clearButton;
        private readonly Button saveButton;
        private readonly Button zoomFitButton;
        private readonly Button zoom100Button;
        private readonly Label statusLabel;
        private readonly string initialWarning;
        private readonly string longNotice;
        private readonly string longNoticeTooltip;
        private readonly float uiScale;
        private readonly RoundedPanel dockSurface;
        private LongNavigator longNavigator;
        private readonly CenteredFlowPanel row1;
        private readonly CenteredFlowPanel row2;
        private readonly System.Windows.Forms.Timer dockTimer;
        private readonly int dockPadX;
        private readonly int dockPadY;
        private readonly int dockGap;
        private readonly Action beforeConfirm;
        private readonly Action beforeCancel;
        private Button selectedColorButton;
        public bool Confirmed;
        public bool Cancelled;
        public Bitmap ResultBitmap;
        private bool closingInternally;
        internal Rectangle DockBoundsForTest { get { return dockSurface.Bounds; } }
        internal RectangleF ImageBoundsForTest { get { return canvas.GetImageDisplayBounds(); } }
        internal Rectangle NavigatorBoundsForTest { get { return longNavigator == null ? Rectangle.Empty : longNavigator.Bounds; } }
        internal bool NavigatorVisibleForTest { get { return longNavigator != null && longNavigator.Visible; } }
        internal string StatusTextForTest { get { return statusLabel.Text; } }
        internal string StatusTooltipForTest { get { return toolTip.GetToolTip(statusLabel); } }
        internal string ToolButtonTextForTest(EditorTool tool) { Button button; return toolButtons.TryGetValue(tool, out button) ? button.Text : null; }
        internal int Row1HeightForTest { get { return row1.Height; } }
        internal int Row2HeightForTest { get { return row2.Height; } }
        internal float UiScaleForTest { get { return uiScale; } }
        internal void LayoutDockForTest() { LayoutAndPositionDock(); }
        internal void ScrollCanvasToEndForTest() { canvas.ScrollToEnd(); }
        internal void ScrollCanvasToStartForTest() { canvas.ScrollToStart(); }
        internal void ConfirmForTest() { Confirm(); }
        internal void CancelForTest() { CancelSession(); }

        public AnnotationEditorForm(Bitmap baseImage, bool isCircle, string captureMode, string warning, Action onBeforeConfirm, Action onBeforeCancel, string longNoticeText = null, string longNoticeTip = null)
        {
            baseBitmap = baseImage;
            circle = isCircle;
            mode = captureMode;
            initialWarning = warning;
            longNotice = longNoticeText;
            longNoticeTooltip = longNoticeTip;
            beforeConfirm = onBeforeConfirm;
            beforeCancel = onBeforeCancel;
            float dpiScale = 1f;
            try { using (Graphics dpiGraphics = Graphics.FromHwnd(IntPtr.Zero)) dpiScale = Math.Max(1f, Math.Min(3f, dpiGraphics.DpiX / 96f)); } catch { }
            uiScale = dpiScale;
            chinese = System.Globalization.CultureInfo.CurrentUICulture.Name.StartsWith("zh", StringComparison.OrdinalIgnoreCase);
            this.AutoScaleMode = AutoScaleMode.None;
            this.FormBorderStyle = FormBorderStyle.None;
            this.StartPosition = FormStartPosition.Manual;
            this.Bounds = Screen.FromPoint(Cursor.Position).Bounds;
            this.TopMost = true;
            this.ShowInTaskbar = false;
            this.KeyPreview = true;
            this.BackColor = UiPalette.Backdrop;
            this.Text = T("截图标注", "Annotate screenshot");
            dockPadX = (int)(14 * uiScale);
            dockPadY = (int)(10 * uiScale);
            dockGap = (int)(6 * uiScale);
            canvas = new EditorCanvas(this, baseBitmap, circle, mode);
            canvas.Dock = DockStyle.Fill;
            this.Controls.Add(canvas);
            dockSurface = new RoundedPanel();
            dockSurface.BackColor = UiPalette.Surface;
            dockSurface.BorderColor = UiPalette.SurfaceBorder;
            dockSurface.CornerRadius = Math.Max(6, (int)(14 * uiScale));
            dockSurface.Visible = false;
            this.Controls.Add(dockSurface);
            dockSurface.BringToFront();
            if (mode == CaptureModes.Long)
            {
                longNavigator = new LongNavigator(canvas, baseBitmap, uiScale, chinese);
                this.Controls.Add(longNavigator);
                longNavigator.BringToFront();
                dockSurface.BringToFront();
                toolTip.SetToolTip(longNavigator, T("长图缩略导航：拖动阴影窗口快速定位，方向键微调，Home/End 到首尾", "Long screenshot overview: drag the shaded window to jump, arrow keys to fine-tune, Home/End for start/end"));
            }
            row1 = new CenteredFlowPanel();
            row1.Size = new Size((int)(900 * uiScale), (int)(40 * uiScale));
            row1.BackColor = Color.Transparent;
            dockSurface.Controls.Add(row1);
            row2 = new CenteredFlowPanel();
            row2.Size = new Size((int)(900 * uiScale), (int)(40 * uiScale));
            row2.BackColor = Color.Transparent;
            dockSurface.Controls.Add(row2);

            AddTool(row1, EditorTool.Select, T("选择", "Select"), T("选择/移动（不是画箭头）：选择已有文字或序号，拖动移动，双击文字编辑，Delete 删除；画箭头请用右侧的 ↗ 工具", "Select/move (not an arrow tool): pick existing text or a number, drag to move, double-click text to edit, Delete removes; use the ↗ tool to draw an arrow"));
            AddTool(row1, EditorTool.Text, "T", T("文字：点击放置文本框；支持中文输入、换行和粘贴纯文本", "Text: click to place a text box; supports IME, new lines, and plain-text paste"));
            AddTool(row1, EditorTool.Rectangle, "▭", T("矩形", "Rectangle"));
            AddTool(row1, EditorTool.Ellipse, "○", T("椭圆", "Ellipse"));
            AddTool(row1, EditorTool.Arrow, "↗", T("箭头", "Arrow"));
            AddTool(row1, EditorTool.Pen, "✎", T("自由画笔", "Freehand pen"));
            AddTool(row1, EditorTool.Mosaic, "▦", T("马赛克", "Mosaic"));
            AddTool(row1, EditorTool.Blur, "◌", T("模糊", "Blur"));
            AddTool(row1, EditorTool.Number, "1", T("序号：点击放置递增编号", "Number: click to place an incrementing marker"));
            row1.Controls.Add(MakeSeparator());

            Label colorLabel = MakeLabel(T("颜色", "Color"));
            colorLabel.Margin = new Padding((int)(10 * uiScale), (int)(7 * uiScale), (int)(2 * uiScale), (int)(5 * uiScale));
            row1.Controls.Add(colorLabel);
            Color[] presets = new Color[] {
                Color.FromArgb(255, 59, 48), Color.FromArgb(255, 149, 0), Color.FromArgb(255, 204, 0), Color.FromArgb(52, 199, 89),
                Color.FromArgb(10, 132, 255), Color.FromArgb(175, 82, 222), Color.White, Color.Black
            };
            for (int i = 0; i < presets.Length; i++)
            {
                Color preset = presets[i];
                Button b = new Button();
                b.Width = (int)(22 * uiScale); b.Height = (int)(22 * uiScale); b.Margin = new Padding((int)(3 * uiScale), (int)(6 * uiScale), 0, (int)(4 * uiScale));
                b.FlatStyle = FlatStyle.Flat; b.BackColor = preset;
                b.FlatAppearance.BorderSize = 1; b.FlatAppearance.BorderColor = UiPalette.ControlBorder;
                b.TabStop = true;
                b.Click += delegate { SelectColor(preset, b); };
                toolTip.SetToolTip(b, T("标注颜色", "Annotation color"));
                row1.Controls.Add(b);
                colorButtons.Add(b);
                if (i == 0) selectedColorButton = b;
            }
            Button customColor = MakeTextButton("…", T("自定义颜色", "Custom color"), 30);
            customColor.Click += delegate
            {
                using (ColorDialog dialog = new ColorDialog())
                {
                    dialog.Color = canvas.CurrentColor;
                    dialog.FullOpen = true;
                    if (dialog.ShowDialog(this) == DialogResult.OK)
                    {
                        customColor.BackColor = dialog.Color;
                        SelectColor(dialog.Color, customColor);
                    }
                }
            };
            row1.Controls.Add(customColor);
            row1.Controls.Add(MakeSeparator());

            Label widthLabel = MakeLabel(T("粗细", "Width"));
            widthLabel.Margin = new Padding((int)(8 * uiScale), (int)(7 * uiScale), (int)(2 * uiScale), (int)(5 * uiScale));
            row1.Controls.Add(widthLabel);
            int[] widths = new int[] { 2, 4, 8 };
            string[] widthNames = new string[] { T("细", "Thin"), T("中", "Medium"), T("粗", "Thick") };
            for (int i = 0; i < widths.Length; i++)
            {
                int wv = widths[i];
                Button b = MakeTextButton(widthNames[i], widthNames[i], 42);
                b.Click += delegate { SelectThickness(wv, b); };
                row1.Controls.Add(b);
                thicknessButtons.Add(b);
                if (i == 1) { b.BackColor = UiPalette.PrimaryHover; }
            }
            row1.Controls.Add(MakeSeparator());
            Label fontLabel = MakeLabel(T("字号", "Font"));
            fontLabel.Margin = new Padding((int)(8 * uiScale), (int)(7 * uiScale), (int)(2 * uiScale), (int)(5 * uiScale));
            row1.Controls.Add(fontLabel);
            NumericUpDown fontBox = new NumericUpDown();
            fontBox.Minimum = 14; fontBox.Maximum = 72; fontBox.Value = 24;
            fontBox.Width = (int)(56 * uiScale); fontBox.Height = (int)(28 * uiScale); fontBox.Margin = new Padding((int)(2 * uiScale), (int)(5 * uiScale), 0, (int)(4 * uiScale));
            fontBox.BackColor = Color.FromArgb(245, 246, 248); fontBox.ForeColor = Color.Black;
            fontBox.ValueChanged += delegate { canvas.SetFontSize((int)fontBox.Value); };
            toolTip.SetToolTip(fontBox, T("文字字号（14–72 px）", "Text size (14–72 px)"));
            row1.Controls.Add(fontBox);

            undoButton = MakeTextButton(T("↶ 撤销", "↶ Undo"), T("撤销 (Ctrl+Z)", "Undo (Ctrl+Z)"), 80);
            undoButton.Click += delegate { canvas.Undo(); };
            row2.Controls.Add(undoButton);
            redoButton = MakeTextButton(T("↷ 重做", "↷ Redo"), T("重做 (Ctrl+Y / Ctrl+Shift+Z)", "Redo (Ctrl+Y / Ctrl+Shift+Z)"), 80);
            redoButton.Click += delegate { canvas.Redo(); };
            row2.Controls.Add(redoButton);
            clearButton = MakeTextButton(T("清空", "Clear"), T("清空全部标注（可撤销）", "Clear all annotations (undoable)"), 62);
            clearButton.Click += delegate { canvas.ClearAll(); };
            row2.Controls.Add(clearButton);
            row2.Controls.Add(MakeSeparator());
            saveButton = MakeTextButton(T("另存为 PNG", "Save as PNG"), T("另存为 PNG，不结束当前截图会话", "Save as PNG without ending this capture session"), 105);
            saveButton.Click += delegate { SaveAs(); };
            row2.Controls.Add(saveButton);
            row2.Controls.Add(MakeSeparator());
            Button cancelButton = MakeTextButton(T("取消", "Cancel"), T("取消本次截图 (Esc)", "Cancel this capture (Esc)"), 62);
            cancelButton.BackColor = UiPalette.Control;
            cancelButton.Click += delegate { CancelSession(); };
            row2.Controls.Add(cancelButton);
            Button confirmButton = MakeTextButton(T("✓ 确认", "✓ Confirm"), T("确认：复制到剪贴板并附加到输入区 (Enter 提交文字后点击)", "Confirm: copy to clipboard and attach to the composer"), 96);
            confirmButton.BackColor = UiPalette.Primary;
            confirmButton.FlatAppearance.BorderColor = UiPalette.PrimaryBorder;
            confirmButton.FlatAppearance.MouseOverBackColor = UiPalette.PrimaryHover;
            confirmButton.Font = new Font("Microsoft YaHei UI", 12.5f * uiScale, FontStyle.Bold, GraphicsUnit.Pixel);
            confirmButton.Click += delegate { Confirm(); };
            row2.Controls.Add(confirmButton);
            if (mode == CaptureModes.Long)
            {
                row2.Controls.Add(MakeSeparator());
                zoomFitButton = MakeTextButton(T("适合宽度", "Fit width"), T("缩放以适合编辑器宽度", "Zoom to fit the editor width"), 82);
                zoomFitButton.Click += delegate { canvas.ZoomFitWidth(); };
                row2.Controls.Add(zoomFitButton);
                zoom100Button = MakeTextButton("100%", "100%", 58);
                zoom100Button.Click += delegate { canvas.ZoomTo100(); };
                row2.Controls.Add(zoom100Button);
                Button zoomOut = MakeTextButton("−", T("缩小", "Zoom out"), 32);
                zoomOut.Click += delegate { canvas.ZoomBy(0.85f); };
                row2.Controls.Add(zoomOut);
                Button zoomIn = MakeTextButton("+", T("放大", "Zoom in"), 32);
                zoomIn.Click += delegate { canvas.ZoomBy(1.18f); };
                row2.Controls.Add(zoomIn);
            }
            statusLabel = MakeLabel("100%");
            statusLabel.AutoSize = false;
            statusLabel.Size = new Size((int)(360 * uiScale), (int)(24 * uiScale));
            statusLabel.TextAlign = ContentAlignment.MiddleLeft;
            statusLabel.AutoEllipsis = true;
            statusLabel.Margin = new Padding((int)(8 * uiScale), (int)(4 * uiScale), 0, 0);
            statusLabel.ForeColor = UiPalette.TextSecondary;
            row2.Controls.Add(statusLabel);

            dockTimer = new System.Windows.Forms.Timer();
            dockTimer.Interval = 80;
            dockTimer.Tick += delegate { LayoutAndPositionDock(); };
            Action positionDock = delegate { LayoutAndPositionDock(); };
            this.Resize += delegate { positionDock(); };
            this.Shown += delegate
            {
                canvas.UpdateLayout();
                SelectTool(EditorTool.Select, toolButtons[EditorTool.Select]);
                SelectColor(presets[0], selectedColorButton);
                SelectThickness(4, thicknessButtons[1]);
                UpdateActionState();
                dockSurface.Visible = true;
                LayoutAndPositionDock();
                dockTimer.Start();
                canvas.Focus();
                if (!String.IsNullOrEmpty(initialWarning)) statusLabel.Text = initialWarning;
            };
            this.FormClosing += delegate(object sender, FormClosingEventArgs e)
            {
                if (!closingInternally && !Confirmed && !Cancelled) Cancelled = true;
            };
            this.FormClosed += delegate
            {
                if (!Confirmed && ResultBitmap != null) { ResultBitmap.Dispose(); ResultBitmap = null; }
            };
        }

        private string T(string zh, string en) { return chinese ? zh : en; }

        private Panel MakeSeparator()
        {
            Panel separator = new Panel();
            separator.Width = Math.Max(1, (int)(1 * uiScale));
            separator.Height = Math.Max(12, (int)(20 * uiScale));
            separator.BackColor = UiPalette.Separator;
            separator.Margin = new Padding((int)(7 * uiScale), (int)(7 * uiScale), (int)(7 * uiScale), (int)(6 * uiScale));
            separator.TabStop = false;
            return separator;
        }

        private void LayoutAndPositionDock()
        {
            if (this.IsDisposed || canvas == null || canvas.IsDisposed || dockSurface == null || dockSurface.IsDisposed) return;
            int formW = this.ClientSize.Width, formH = this.ClientSize.Height;
            if (formW <= 0 || formH <= 0) return;
            int outerMargin = Math.Max(8, (int)(10 * uiScale));
            int maxSurfaceW = Math.Max((int)(260 * uiScale), formW - outerMargin * 2);
            int surfaceW = Math.Min((int)(1080 * uiScale), maxSurfaceW);
            int innerW = Math.Max((int)(200 * uiScale), surfaceW - dockPadX * 2);
            row1.Width = innerW;
            row1.PerformLayout();
            int h1 = Math.Max((int)(34 * uiScale), row1.Height);
            row2.Width = innerW;
            row2.PerformLayout();
            int h2 = Math.Max((int)(34 * uiScale), row2.Height);
            int surfaceH = dockPadY * 2 + h1 + dockGap + h2;
            row1.Location = new Point(dockPadX, dockPadY);
            row2.Location = new Point(dockPadX, dockPadY + h1 + dockGap);
            if (dockSurface.Width != surfaceW || dockSurface.Height != surfaceH)
                dockSurface.Size = new Size(surfaceW, surfaceH);
            RectangleF image = canvas.GetImageDisplayBounds();
            float visibleLeft = Math.Max(0f, image.Left);
            float visibleRight = Math.Min(formW, image.Right);
            int centerX = visibleRight > visibleLeft ? (int)Math.Round((visibleLeft + visibleRight) / 2f) : formW / 2;
            int x = centerX - surfaceW / 2;
            x = Math.Max(outerMargin, Math.Min(formW - surfaceW - outerMargin, x));
            int gapBelow = Math.Max(8, (int)(10 * uiScale));
            int belowY = (int)Math.Round(image.Y + image.Height) + gapBelow;
            int bottomMargin = Math.Max(18, (int)(24 * uiScale));
            int fallbackY = formH - surfaceH - bottomMargin;
            int y;
            if (image.Height > 0 && belowY >= outerMargin && belowY + surfaceH <= formH - outerMargin) y = belowY;
            else y = fallbackY;
            y = Math.Max(outerMargin, Math.Min(formH - surfaceH - outerMargin, y));
            if (dockSurface.Location.X != x || dockSurface.Location.Y != y)
                dockSurface.Location = new Point(x, y);
            if (mode == CaptureModes.Long)
            {
                int reserve = Math.Max(0, formH - dockSurface.Top + Math.Max(6, (int)(10 * uiScale)));
                canvas.SetBottomReserve(reserve);
                LayoutLongNavigator(formW, formH, outerMargin);
            }
            else canvas.SetBottomReserve(0);
        }

        private void LayoutLongNavigator(int formW, int formH, int outerMargin)
        {
            if (longNavigator == null || longNavigator.IsDisposed) return;
            int navW = Math.Max(56, (int)(78 * uiScale));
            int navX = formW - navW - SystemInformation.VerticalScrollBarWidth - Math.Max(8, (int)(12 * uiScale));
            if (navX < outerMargin) navX = outerMargin;
            int navY = Math.Max(8, (int)(18 * uiScale));
            int gap = Math.Max(8, (int)(12 * uiScale));
            int bottom = formH - navY;
            if (dockSurface.Visible) bottom = Math.Min(bottom, dockSurface.Top - gap);
            int navH = Math.Max((int)(120 * uiScale), bottom - navY);
            if (navY + navH > formH - 4) navH = Math.Max(96, formH - navY - 4);
            Rectangle target = new Rectangle(navX, navY, navW, navH);
            if (longNavigator.Bounds != target) longNavigator.Bounds = target;
            if (!longNavigator.Visible) longNavigator.Visible = true;
            longNavigator.Invalidate();
        }

        public void RefreshLongNavigator()
        {
            if (longNavigator != null && !longNavigator.IsDisposed && longNavigator.Visible) longNavigator.Invalidate();
        }

        private Label MakeLabel(string text)
        {
            Label label = new Label();
            label.Text = text;
            label.AutoSize = true;
            label.ForeColor = UiPalette.TextPrimary;
            label.BackColor = Color.Transparent;
            label.Font = new Font("Segoe UI", 12f * uiScale, FontStyle.Regular, GraphicsUnit.Pixel);
            label.Margin = new Padding((int)(4 * uiScale), (int)(7 * uiScale), (int)(2 * uiScale), (int)(5 * uiScale));
            return label;
        }

        private Button MakeTextButton(string text, string tip, int width)
        {
            Button b = new Button();
            b.Text = text;
            b.Width = (int)(width * uiScale); b.Height = (int)(30 * uiScale);
            b.Margin = new Padding((int)(3 * uiScale), (int)(3 * uiScale), (int)(2 * uiScale), (int)(3 * uiScale));
            b.FlatStyle = FlatStyle.Flat;
            b.BackColor = UiPalette.Control;
            b.ForeColor = UiPalette.TextPrimary;
            b.FlatAppearance.BorderColor = UiPalette.ControlBorder;
            b.FlatAppearance.MouseOverBackColor = UiPalette.ControlHover;
            b.FlatAppearance.BorderSize = 1;
            b.Font = new Font("Microsoft YaHei UI", 12f * uiScale, FontStyle.Regular, GraphicsUnit.Pixel);
            b.TabStop = true;
            b.UseVisualStyleBackColor = false;
            toolTip.SetToolTip(b, tip);
            return b;
        }

        private void AddTool(CenteredFlowPanel row, EditorTool tool, string glyph, string tip)
        {
            Button b = new Button();
            b.Text = glyph;
            b.Width = (int)(38 * uiScale); b.Height = (int)(30 * uiScale);
            b.Margin = new Padding((int)(2 * uiScale), (int)(3 * uiScale), (int)(2 * uiScale), (int)(3 * uiScale));
            b.FlatStyle = FlatStyle.Flat;
            b.BackColor = UiPalette.Control;
            b.ForeColor = UiPalette.TextPrimary;
            b.FlatAppearance.BorderColor = UiPalette.ControlBorder;
            b.FlatAppearance.MouseOverBackColor = UiPalette.ControlHover;
            b.FlatAppearance.BorderSize = 1;
            b.Font = new Font("Segoe UI Symbol", 15f * uiScale, FontStyle.Bold, GraphicsUnit.Pixel);
            if (tool == EditorTool.Select)
            {
                // The old "↖" looked like an arrow-drawing tool and was mistaken for a broken arrow.
                // Use an explicit text label instead; this tool only selects/moves existing annotations.
                b.Font = new Font("Microsoft YaHei UI", 12f * uiScale, FontStyle.Bold, GraphicsUnit.Pixel);
                Size measured = TextRenderer.MeasureText(glyph, b.Font);
                b.Width = Math.Max((int)(38 * uiScale), measured.Width + (int)(14 * uiScale));
            }
            b.TabStop = true;
            b.UseVisualStyleBackColor = false;
            toolTip.SetToolTip(b, tip);
            EditorTool captured = tool;
            Button capturedButton = b;
            b.Click += delegate { SelectTool(captured, capturedButton); };
            row.Controls.Add(b);
            toolButtons[tool] = b;
        }

        private void SelectTool(EditorTool tool, Button button)
        {
            foreach (KeyValuePair<EditorTool, Button> pair in toolButtons)
            {
                pair.Value.BackColor = pair.Key == tool ? UiPalette.PrimaryHover : UiPalette.Control;
                pair.Value.FlatAppearance.BorderColor = pair.Key == tool ? UiPalette.PrimaryBorder : UiPalette.ControlBorder;
            }
            canvas.SetTool(tool);
        }

        private void SelectColor(Color color, Button button)
        {
            foreach (Button b in colorButtons) if (b != button) b.FlatAppearance.BorderColor = UiPalette.ControlBorder;
            if (button != null) button.FlatAppearance.BorderColor = Color.White;
            if (selectedColorButton != null && selectedColorButton != button) selectedColorButton.FlatAppearance.BorderColor = UiPalette.ControlBorder;
            selectedColorButton = button;
            canvas.SetColor(color);
            UpdateActionState();
        }

        private void SelectThickness(int width, Button button)
        {
            foreach (Button b in thicknessButtons) { b.BackColor = UiPalette.Control; b.FlatAppearance.BorderColor = UiPalette.ControlBorder; }
            if (button != null) { button.BackColor = UiPalette.PrimaryHover; button.FlatAppearance.BorderColor = UiPalette.PrimaryBorder; }
            canvas.SetStrokeWidth(width);
            UpdateActionState();
        }

        public void UpdateActionState()
        {
            if (undoButton == null) return;
            undoButton.Enabled = canvas.CanUndo;
            redoButton.Enabled = canvas.CanRedo;
            clearButton.Enabled = canvas.CanClear;
            string notice = null;
            string noticeTip = null;
            if (!String.IsNullOrEmpty(initialWarning))
            {
                notice = initialWarning;
                noticeTip = initialWarning;
            }
            if (!String.IsNullOrEmpty(longNotice))
            {
                if (notice == null) notice = longNotice;
                noticeTip = String.IsNullOrEmpty(noticeTip) ? (longNoticeTooltip ?? longNotice) : (noticeTip + "\r\n" + (longNoticeTooltip ?? longNotice));
            }
            if (notice != null)
            {
                statusLabel.Text = notice;
                statusLabel.ForeColor = UiPalette.Warning;
                this.toolTip.SetToolTip(statusLabel, noticeTip ?? notice);
                return;
            }
            string scaleText = (int)Math.Round(canvas.Zoom * 100) + "%";
            if (mode == CaptureModes.Long) statusLabel.Text = T("长图 ", "Long ") + baseBitmap.Width + "×" + baseBitmap.Height + "  ·  " + scaleText;
            else statusLabel.Text = baseBitmap.Width + "×" + baseBitmap.Height + "  ·  " + scaleText;
            statusLabel.ForeColor = UiPalette.TextSecondary;
            if (mode == CaptureModes.Long)
                this.toolTip.SetToolTip(statusLabel, T("Ctrl+滚轮 缩放 · Home/End 长图首尾 · Ctrl+Z 撤销 · Esc 取消", "Ctrl+wheel zoom · Home/End jump to start/end · Ctrl+Z undo · Esc cancel"));
            else
                this.toolTip.SetToolTip(statusLabel, T("Ctrl+Z 撤销 · Ctrl+Y / Ctrl+Shift+Z 重做 · Esc 取消 · Delete 删除选中", "Ctrl+Z undo · Ctrl+Y / Ctrl+Shift+Z redo · Esc cancel · Delete removes the selected item"));
        }

        private void SaveAs()
        {
            string code, message;
            Bitmap flattened = canvas.BuildFinal(out code, out message);
            if (flattened == null)
            {
                MessageBox.Show(this, T("无法导出 PNG：", "Unable to export PNG: ") + (message ?? code ?? ""), T("另存为失败", "Save failed"), MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            try
            {
                string encodeError;
                byte[] bytes = ImageOperations.EncodePng(flattened, circle, out encodeError);
                if (bytes == null)
                {
                    MessageBox.Show(this, T("无法导出 PNG：", "Unable to export PNG: ") + encodeError, T("另存为失败", "Save failed"), MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return;
                }
                using (SaveFileDialog dialog = new SaveFileDialog())
                {
                    dialog.Title = T("另存为 PNG", "Save as PNG");
                    dialog.Filter = "PNG image (*.png)|*.png";
                    dialog.AddExtension = true;
                    dialog.DefaultExt = "png";
                    dialog.OverwritePrompt = true;
                    dialog.FileName = "DSH Screenshot " + DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss") + ".png";
                    if (dialog.ShowDialog(this) != DialogResult.OK) return;
                    try { File.WriteAllBytes(dialog.FileName, bytes); }
                    catch (Exception ex)
                    {
                        MessageBox.Show(this, T("保存失败：", "Save failed: ") + ex.Message, T("另存为失败", "Save failed"), MessageBoxButtons.OK, MessageBoxIcon.Error);
                        return;
                    }
                    statusLabel.Text = T("已另存为：", "Saved as: ") + dialog.FileName;
                    this.toolTip.SetToolTip(statusLabel, statusLabel.Text);
                    canvas.Focus();
                }
            }
            finally { flattened.Dispose(); }
        }

        private void Confirm()
        {
            canvas.CommitTextEditing();
            string code, message;
            Bitmap final = canvas.BuildFinal(out code, out message);
            if (final == null)
            {
                MessageBox.Show(this, T("导出失败：", "Export failed: ") + (message ?? code ?? ""), T("截图导出失败", "Export failed"), MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            ResultBitmap = final;
            Confirmed = true;
            closingInternally = true;
            if (beforeConfirm != null) { try { beforeConfirm(); } catch { } }
            this.Close();
        }

        public void CancelSession()
        {
            if (Confirmed) return;
            Cancelled = true;
            closingInternally = true;
            if (beforeCancel != null) { try { beforeCancel(); } catch { } }
            this.Close();
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (canvas.IsEditingText)
            {
                return base.ProcessCmdKey(ref msg, keyData);
            }
            if (keyData == Keys.Escape)
            {
                CancelSession();
                return true;
            }
            if (keyData == (Keys.Control | Keys.Z))
            {
                canvas.Undo();
                return true;
            }
            if (keyData == (Keys.Control | Keys.Y) || keyData == (Keys.Control | Keys.Shift | Keys.Z))
            {
                canvas.Redo();
                return true;
            }
            if (mode == CaptureModes.Long && canvas.Focused && keyData == Keys.Home)
            {
                canvas.ScrollToStart();
                return true;
            }
            if (mode == CaptureModes.Long && canvas.Focused && keyData == Keys.End)
            {
                canvas.ScrollToEnd();
                return true;
            }
            if (keyData == Keys.Delete || keyData == Keys.Back)
            {
                if (canvas.Focused)
                {
                    canvas.DeleteSelected();
                    return true;
                }
                return base.ProcessCmdKey(ref msg, keyData);
            }
            if (keyData == Keys.Enter)
            {
                if (canvas.Focused)
                {
                    canvas.EditSelected();
                    return true;
                }
                return base.ProcessCmdKey(ref msg, keyData);
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            canvas.HandleWheel(e.Delta, ModifierKeys, e.Location);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (!Confirmed && ResultBitmap != null) { ResultBitmap.Dispose(); ResultBitmap = null; }
                if (dockTimer != null) { try { dockTimer.Stop(); dockTimer.Dispose(); } catch { } }
                toolTip.Dispose();
                if (baseBitmap != null) baseBitmap.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
