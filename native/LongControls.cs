using System;
using System.Drawing;
using System.Windows.Forms;

namespace DshScreenshot
{
    public sealed class LongControlsForm : Form
    {
        private readonly Action onTogglePause;
        private readonly Action onFinish;
        private readonly Action onCancel;
        private readonly bool chinese;
        private readonly float uiScale;
        private readonly Button pauseButton;
        private readonly Button finishButton;
        private readonly Label progressLabel;
        private readonly Label titleLabel;
        private bool closingInternal;
        private bool cancelled;

        public LongControlsForm(Action togglePause, Action finish, Action cancel)
        {
            onTogglePause = togglePause;
            onFinish = finish;
            onCancel = cancel;
            chinese = System.Globalization.CultureInfo.CurrentUICulture.Name.StartsWith("zh", StringComparison.OrdinalIgnoreCase);
            float dpiScale = 1f;
            try { using (Graphics dpiGraphics = Graphics.FromHwnd(IntPtr.Zero)) dpiScale = Math.Max(1f, Math.Min(3f, dpiGraphics.DpiX / 96f)); } catch { }
            uiScale = dpiScale;
            this.AutoScaleMode = AutoScaleMode.None;
            this.FormBorderStyle = FormBorderStyle.None;
            this.StartPosition = FormStartPosition.Manual;
            this.TopMost = true;
            this.ShowInTaskbar = false;
            this.Size = new Size((int)(560 * uiScale), (int)(58 * uiScale));
            this.BackColor = UiPalette.Surface;
            this.Text = "DSH Screenshot";
            titleLabel = new Label();
            titleLabel.AutoSize = false;
            titleLabel.Location = new Point((int)(14 * uiScale), (int)(8 * uiScale));
            titleLabel.Size = new Size((int)(530 * uiScale), (int)(20 * uiScale));
            titleLabel.ForeColor = UiPalette.TextPrimary;
            titleLabel.Font = new Font("Microsoft YaHei UI", 13f * uiScale, FontStyle.Bold, GraphicsUnit.Pixel);
            titleLabel.Text = chinese ? "长截屏：即将自动向下滚动，请勿切换窗口" : "Scrolling capture: auto-scroll starting; keep this window in front";
            this.Controls.Add(titleLabel);
            progressLabel = new Label();
            progressLabel.AutoSize = false;
            progressLabel.Location = new Point((int)(14 * uiScale), (int)(31 * uiScale));
            progressLabel.Size = new Size((int)(245 * uiScale), (int)(20 * uiScale));
            progressLabel.ForeColor = UiPalette.TextSecondary;
            progressLabel.Font = new Font("Microsoft YaHei UI", 12f * uiScale, FontStyle.Regular, GraphicsUnit.Pixel);
            progressLabel.Text = "0 px";
            this.Controls.Add(progressLabel);
            pauseButton = MakeButton(chinese ? "暂停" : "Pause", 72);
            pauseButton.Location = new Point((int)(272 * uiScale), (int)(22 * uiScale));
            pauseButton.Click += delegate { if (onTogglePause != null) onTogglePause(); };
            this.Controls.Add(pauseButton);
            finishButton = MakeButton(chinese ? "完成" : "Finish", 72);
            finishButton.Location = new Point((int)(350 * uiScale), (int)(22 * uiScale));
            finishButton.Enabled = false;
            finishButton.Click += delegate { if (onFinish != null) onFinish(); };
            this.Controls.Add(finishButton);
            Button cancelButton = MakeButton(chinese ? "取消" : "Cancel", 72);
            cancelButton.Location = new Point((int)(428 * uiScale), (int)(22 * uiScale));
            cancelButton.BackColor = UiPalette.Control;
            cancelButton.Click += delegate { if (onCancel != null) onCancel(); };
            this.Controls.Add(cancelButton);
        }

        private Button MakeButton(string text, int width)
        {
            Button b = new Button();
            b.Text = text;
            b.Size = new Size((int)(width * uiScale), (int)(26 * uiScale));
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderSize = 1;
            b.FlatAppearance.BorderColor = UiPalette.ControlBorder;
            b.BackColor = UiPalette.Control;
            b.ForeColor = UiPalette.TextPrimary;
            b.Font = new Font("Microsoft YaHei UI", 12f * uiScale, FontStyle.Regular, GraphicsUnit.Pixel);
            b.TabStop = false;
            return b;
        }

        public void PositionNear(Rectangle selectionScreen, Rectangle monitorBounds)
        {
            int w = this.Width, h = this.Height;
            int x = selectionScreen.Left;
            int y = selectionScreen.Bottom + 8;
            if (y + h > monitorBounds.Bottom - 6) y = selectionScreen.Top - h - 8;
            if (y < monitorBounds.Top + 6)
            {
                y = Math.Max(monitorBounds.Top + 6, Math.Min(monitorBounds.Bottom - h - 6, selectionScreen.Top + 8));
                x = selectionScreen.Left + 8;
            }
            if (x + w > monitorBounds.Right - 6) x = monitorBounds.Right - w - 6;
            if (x < monitorBounds.Left + 6) x = monitorBounds.Left + 6;
            this.Location = new Point(x, y);
        }

        public void UpdateProgress(string text)
        {
            if (!this.IsDisposed) progressLabel.Text = text;
        }

        public void UpdateCountdown(string text)
        {
            if (!this.IsDisposed) titleLabel.Text = text;
        }

        public void SetPaused(bool paused)
        {
            if (!this.IsDisposed) pauseButton.Text = paused ? (chinese ? "继续" : "Resume") : (chinese ? "暂停" : "Pause");
        }

        public void SetFinishEnabled(bool enabled)
        {
            if (!this.IsDisposed) finishButton.Enabled = enabled;
        }

        public void CloseSilently()
        {
            closingInternal = true;
            if (!this.IsDisposed) this.Close();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!closingInternal && !cancelled)
            {
                cancelled = true;
                if (onCancel != null) onCancel();
            }
            base.OnFormClosing(e);
        }
    }
}
