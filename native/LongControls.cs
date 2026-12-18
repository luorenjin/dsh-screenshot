using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace DshScreenshot
{
    public enum LongControlsPhase { Preparing, Scrolling, Paused, Manual, Generating, Error, ConfirmCancel }
    public enum LongEndReason { AutoBottom, UserFinished, LimitReached }

    /// <summary>
    /// Explicit, keyboard-operable status card for scrolling capture. It owns presentation only;
    /// the helper owns capture state and decides when cancel needs confirmation.
    /// </summary>
    public sealed class LongControlsForm : Form
    {
        private enum ActionStyle { Primary, Neutral, Quiet, Danger }

        private readonly Action onStartManual;
        private readonly Action onStartAuto;
        private readonly Action onTogglePause;
        private readonly Action onFinish;
        private readonly Action onReselect;
        private readonly Action onCancelRequested;
        private readonly Action onCancelAborted;
        private readonly Action onCancelConfirmed;
        private readonly bool chinese;
        private readonly float uiScale;
        private readonly RoundedPanel surface;
        private readonly Label dotLabel;
        private readonly Label titleLabel;
        private readonly Label metaLabel;
        private readonly Button primaryButton;
        private readonly Button secondaryButton;
        private readonly Button tertiaryButton;
        private readonly Button quaternaryButton;
        private readonly ToolTip toolTip = new ToolTip();
        private readonly HashSet<int> heldShortcutKeys = new HashSet<int>();
        private readonly NativeMethods.LowLevelKeyboardProc keyboardProc;
        private readonly int compactHeight;
        private readonly int normalHeight;
        private Action primaryAction;
        private Action secondaryAction;
        private Action tertiaryAction;
        private Action quaternaryAction;
        private LongControlsPhase phase = LongControlsPhase.Preparing;
        private bool closingInternal;
        private bool compact;
        private bool excludedFromCapture;
        private bool placedOutsideSelection;
        private bool hasAnchor;
        private IntPtr keyboardHook = IntPtr.Zero;
        private Rectangle anchorSelection;
        private Rectangle anchorMonitor;

        public LongControlsForm(Action onStartManual, Action onStartAuto, Action onTogglePause, Action onFinish, Action onReselect, Action onCancelRequested, Action onCancelAborted, Action onCancelConfirmed)
        {
            this.onStartManual = onStartManual;
            this.onStartAuto = onStartAuto;
            this.onTogglePause = onTogglePause;
            this.onFinish = onFinish;
            this.onReselect = onReselect;
            this.onCancelRequested = onCancelRequested;
            this.onCancelAborted = onCancelAborted;
            this.onCancelConfirmed = onCancelConfirmed;
            chinese = System.Globalization.CultureInfo.CurrentUICulture.Name.StartsWith("zh", StringComparison.OrdinalIgnoreCase);
            float dpiScale = 1f;
            try { using (Graphics dpiGraphics = Graphics.FromHwnd(IntPtr.Zero)) dpiScale = Math.Max(1f, Math.Min(3f, dpiGraphics.DpiX / 96f)); } catch { }
            uiScale = dpiScale;
            compactHeight = (int)(54 * uiScale);
            normalHeight = (int)(102 * uiScale);
            this.AutoScaleMode = AutoScaleMode.None;
            this.FormBorderStyle = FormBorderStyle.None;
            this.StartPosition = FormStartPosition.Manual;
            this.TopMost = true;
            this.ShowInTaskbar = false;
            this.KeyPreview = true;
            keyboardProc = KeyboardHookProc;
            this.Text = "DSH Screenshot";
            this.BackColor = UiPalette.Surface;
            this.Size = new Size((int)(720 * uiScale), normalHeight);
            this.SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw, true);
            toolTip.ShowAlways = true;

            surface = new RoundedPanel();
            surface.Dock = DockStyle.Fill;
            surface.BackColor = UiPalette.Surface;
            surface.BorderColor = UiPalette.SurfaceBorder;
            surface.CornerRadius = Math.Max(8, (int)(14 * uiScale));
            this.Controls.Add(surface);

            dotLabel = new Label();
            dotLabel.AutoSize = true;
            dotLabel.Text = "●";
            dotLabel.BackColor = Color.Transparent;
            dotLabel.ForeColor = UiPalette.PrimaryBorder;
            dotLabel.Font = new Font("Microsoft YaHei UI", 10f * uiScale, FontStyle.Regular, GraphicsUnit.Pixel);
            surface.Controls.Add(dotLabel);

            titleLabel = new Label();
            titleLabel.AutoSize = false;
            titleLabel.AutoEllipsis = true;
            titleLabel.ForeColor = UiPalette.TextPrimary;
            titleLabel.BackColor = Color.Transparent;
            titleLabel.Font = new Font("Microsoft YaHei UI", 14f * uiScale, FontStyle.Bold, GraphicsUnit.Pixel);
            titleLabel.Text = T("准备滚动截屏", "Ready to scroll");
            surface.Controls.Add(titleLabel);

            metaLabel = new Label();
            metaLabel.AutoSize = false;
            metaLabel.AutoEllipsis = true;
            metaLabel.TextAlign = ContentAlignment.MiddleRight;
            metaLabel.ForeColor = UiPalette.TextSecondary;
            metaLabel.BackColor = Color.Transparent;
            metaLabel.Font = new Font("Microsoft YaHei UI", 12.5f * uiScale, FontStyle.Regular, GraphicsUnit.Pixel);
            surface.Controls.Add(metaLabel);

            primaryButton = MakeActionButton();
            secondaryButton = MakeActionButton();
            tertiaryButton = MakeActionButton();
            quaternaryButton = MakeActionButton();
            primaryButton.Click += delegate { if (primaryAction != null) primaryAction(); };
            secondaryButton.Click += delegate { if (secondaryAction != null) secondaryAction(); };
            tertiaryButton.Click += delegate { if (tertiaryAction != null) tertiaryAction(); };
            quaternaryButton.Click += delegate { if (quaternaryAction != null) quaternaryAction(); };
            surface.Controls.Add(primaryButton);
            surface.Controls.Add(secondaryButton);
            surface.Controls.Add(tertiaryButton);
            surface.Controls.Add(quaternaryButton);
            LayoutHeader();
            ShowPreparing(0, 0);
        }

        private string T(string zh, string en) { return chinese ? zh : en; }

        private static string N(int value) { return value.ToString("N0"); }

        private Button MakeActionButton()
        {
            Button b = new Button();
            b.FlatStyle = FlatStyle.Flat;
            b.UseVisualStyleBackColor = false;
            b.TabStop = true;
            b.Visible = false;
            b.Height = (int)(36 * uiScale);
            b.Font = new Font("Microsoft YaHei UI", 13f * uiScale, FontStyle.Regular, GraphicsUnit.Pixel);
            b.FlatAppearance.BorderSize = 1;
            return b;
        }

        private void LayoutHeader()
        {
            int pad = (int)(16 * uiScale);
            dotLabel.Location = new Point(pad, (int)(15 * uiScale));
            titleLabel.Location = new Point(pad + (int)(23 * uiScale), (int)(11 * uiScale));
            titleLabel.Size = new Size((int)(352 * uiScale), (int)(24 * uiScale));
            metaLabel.Location = new Point(pad + (int)(378 * uiScale), (int)(14 * uiScale));
            metaLabel.Size = new Size(Math.Max((int)(100 * uiScale), this.Width - pad * 2 - (int)(378 * uiScale)), (int)(21 * uiScale));
        }

        private void SetCompact(bool value)
        {
            if (compact == value) return;
            compact = value;
            int targetH = compact ? compactHeight : normalHeight;
            if (this.Height != targetH) this.Height = targetH;
            if (hasAnchor) Reposition();
        }

        private void StyleButton(Button button, ActionStyle style, bool enabled)
        {
            button.Enabled = enabled;
            button.ForeColor = enabled ? UiPalette.TextPrimary : UiPalette.TextSecondary;
            button.Font = new Font("Microsoft YaHei UI", 13f * uiScale, (style == ActionStyle.Primary && enabled) ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel);
            if (style == ActionStyle.Primary && enabled)
            {
                button.BackColor = UiPalette.Primary;
                button.FlatAppearance.BorderColor = UiPalette.PrimaryBorder;
                button.FlatAppearance.MouseOverBackColor = UiPalette.PrimaryHover;
                button.FlatAppearance.MouseDownBackColor = UiPalette.PrimaryHover;
            }
            else if (style == ActionStyle.Danger && enabled)
            {
                button.BackColor = UiPalette.Danger;
                button.FlatAppearance.BorderColor = UiPalette.DangerBorder;
                button.FlatAppearance.MouseOverBackColor = UiPalette.DangerHover;
                button.FlatAppearance.MouseDownBackColor = UiPalette.DangerHover;
            }
            else if (style == ActionStyle.Quiet && enabled)
            {
                button.BackColor = UiPalette.Surface;
                button.FlatAppearance.BorderColor = UiPalette.SurfaceBorder;
                button.FlatAppearance.MouseOverBackColor = UiPalette.ControlHover;
                button.FlatAppearance.MouseDownBackColor = UiPalette.Control;
                button.ForeColor = UiPalette.TextSecondary;
            }
            else
            {
                button.BackColor = UiPalette.Control;
                button.FlatAppearance.BorderColor = UiPalette.ControlBorder;
                button.FlatAppearance.MouseOverBackColor = UiPalette.ControlHover;
                button.FlatAppearance.MouseDownBackColor = UiPalette.Control;
            }
        }

        private void SetAction(Button button, string text, Action action, ButtonStyleToken style, bool visible, bool enabled, string tip, out Action bound)
        {
            button.Visible = visible;
            button.Tag = visible;
            button.Text = visible ? (text ?? "") : "";
            StyleButton(button, (ActionStyle)(int)style, enabled);
            if (visible)
            {
                int measured = TextRenderer.MeasureText(button.Text, button.Font).Width + (int)(28 * uiScale);
                button.Width = Math.Max((int)(74 * uiScale), measured);
                button.Height = (int)(36 * uiScale);
                toolTip.SetToolTip(button, tip ?? button.Text);
                button.AccessibleName = text ?? "";
            }
            bound = (visible && enabled) ? action : null;
        }

        // C# 5: a tiny wrapper lets SetAction take an out-bound callback while keeping a clean call site.
        private enum ButtonStyleToken { Primary = 0, Neutral = 1, Quiet = 2, Danger = 3 }

        private void LayoutButtons()
        {
            Button[] buttons = new Button[] { primaryButton, secondaryButton, tertiaryButton, quaternaryButton };
            int gap = (int)(10 * uiScale);
            int total = 0, visibleCount = 0;
            for (int i = 0; i < buttons.Length; i++)
            {
                // Button.Visible is effective visibility: it reads false until the parent form is
                // shown. Use the planned state recorded by SetAction so layout is already valid in
                // the very first frame after Show (otherwise every button remains at 0,0).
                if (!IsPlannedVisible(buttons[i])) continue;
                total += buttons[i].Width;
                visibleCount++;
            }
            total += Math.Max(0, visibleCount - 1) * gap;
            int x = Math.Max((int)(8 * uiScale), (this.Width - total) / 2);
            int y = (int)(52 * uiScale);
            for (int i = 0; i < buttons.Length; i++)
            {
                Button b = buttons[i];
                if (!IsPlannedVisible(b)) continue;
                b.Location = new Point(x, y);
                x += b.Width + gap;
            }
        }

        private static bool IsPlannedVisible(Button button)
        {
            return button.Tag is bool && (bool)button.Tag;
        }

        private void SetHeader(string title, string meta, Color dotColor, string titleTip, string metaTip)
        {
            titleLabel.Text = title ?? "";
            metaLabel.Text = meta ?? "";
            dotLabel.ForeColor = dotColor;
            toolTip.SetToolTip(titleLabel, titleTip ?? titleLabel.Text);
            toolTip.SetToolTip(metaLabel, metaTip ?? metaLabel.Text);
        }

        public void ShowPreparing(int selectionWidth, int selectionHeight)
        {
            phase = LongControlsPhase.Preparing;
            SetCompact(false);
            string meta = selectionWidth > 0 ? T("选区 " + selectionWidth + " × " + selectionHeight, "Selection " + selectionWidth + " × " + selectionHeight) : "";
            SetHeader(T("选择滚动方式", "Choose how to scroll"), meta, UiPalette.PrimaryBorder, T("手动滚动可向上或向下补齐；自动滚动只会向下", "Manual scrolling fills both up and down; automatic scrolling only moves down"), null);
            Action ignored;
            SetAction(primaryButton, T("手动滚动（推荐）  Enter", "Manual scroll (recommended)  Enter"), onStartManual, ButtonStyleToken.Primary, true, true, T("由你在选区内上下滚动鼠标滚轮，把长图补齐 (Enter)", "Scroll the mouse wheel up or down inside the selection to fill the long screenshot (Enter)"), out ignored);
            primaryAction = ignored;
            SetAction(secondaryButton, T("自动向下滚动", "Auto-scroll down"), onStartAuto, ButtonStyleToken.Neutral, true, true, T("自动向下滚动鼠标滚轮并拼接，直到页面底部", "Automatically scroll down and stitch until the bottom"), out ignored);
            secondaryAction = ignored;
            SetAction(tertiaryButton, T("重新框选", "Select again"), onReselect, ButtonStyleToken.Quiet, true, true, T("重新拖动选择截取区域", "Drag to choose the capture area again"), out ignored);
            tertiaryAction = ignored;
            SetAction(quaternaryButton, T("取消", "Cancel"), onCancelRequested, ButtonStyleToken.Quiet, true, true, T("取消本次截图 (Esc)", "Cancel this capture (Esc)"), out ignored);
            quaternaryAction = ignored;
            LayoutButtons();
            FocusPrimary();
        }

        public void ShowScrolling(string progress, bool canFinish)
        {
            phase = LongControlsPhase.Scrolling;
            SetCompact(false);
            SetHeader(T("正在向下滚动", "Scrolling down"), progress, UiPalette.PrimaryBorder, T("自动向下滚动并拼接；按空格键暂停", "Auto-scrolling and stitching; press Space to pause"), null);
            Action ignored;
            SetAction(primaryButton, T("暂停  Space", "Pause  Space"), onTogglePause, ButtonStyleToken.Primary, true, true, T("暂停自动滚动 (Space)", "Pause auto-scroll (Space)"), out ignored);
            primaryAction = ignored;
            SetAction(secondaryButton, T("结束并预览", "Stop and preview"), onFinish, ButtonStyleToken.Neutral, true, canFinish, canFinish ? T("现在停止滚动并进入长图预览", "Stop scrolling now and preview the result") : T("至少捕获一段新内容后可用", "Available after at least one new section is captured"), out ignored);
            secondaryAction = ignored;
            SetAction(tertiaryButton, T("取消", "Cancel"), onCancelRequested, ButtonStyleToken.Quiet, true, true, T("请求取消本次长截屏 (Esc)", "Request to cancel this capture (Esc)"), out ignored);
            tertiaryAction = ignored;
            SetAction(quaternaryButton, "", null, ButtonStyleToken.Quiet, false, false, null, out ignored);
            quaternaryAction = ignored;
            LayoutButtons();
        }

        public void ShowPaused(string progress, bool canFinish)
        {
            phase = LongControlsPhase.Paused;
            SetCompact(false);
            SetHeader(T("已暂停 · 页面保持不动", "Paused · page is not moving"), progress, UiPalette.Warning, T("自动滚动已暂停，页面不会继续移动", "Auto-scroll is paused"), null);
            Action ignored;
            SetAction(primaryButton, T("继续滚动  Space", "Resume scrolling  Space"), onTogglePause, ButtonStyleToken.Primary, true, true, T("继续自动向下滚动 (Space)", "Resume auto-scroll (Space)"), out ignored);
            primaryAction = ignored;
            SetAction(secondaryButton, T("结束并预览", "Stop and preview"), onFinish, ButtonStyleToken.Neutral, true, canFinish, T("用已捕获的内容生成长图预览", "Build a preview from what has been captured"), out ignored);
            secondaryAction = ignored;
            SetAction(tertiaryButton, T("取消", "Cancel"), onCancelRequested, ButtonStyleToken.Quiet, true, true, T("请求取消本次长截屏 (Esc)", "Request to cancel this capture (Esc)"), out ignored);
            tertiaryAction = ignored;
            SetAction(quaternaryButton, "", null, ButtonStyleToken.Quiet, false, false, null, out ignored);
            quaternaryAction = ignored;
            LayoutButtons();
        }

        public void ShowManual(string progress)
        {
            ShowManual(progress, false);
        }

        public void ShowManual(string progress, bool ambiguous)
        {
            phase = LongControlsPhase.Manual;
            SetCompact(false);
            if (ambiguous)
            {
                SetHeader(T("内容相似，本次未追加", "Similar content skipped — not appended"), progress, UiPalette.Warning,
                    T("无法确认这一屏是否已经出现，先不追加并继续监听；继续缓慢滚动即可恢复", "Could not confirm whether this screen was already captured; it was not appended. Keep scrolling slowly to recover"), null);
            }
            else
            {
                SetHeader(T("手动滚动中 · 上下滚动鼠标补齐", "Manual scrolling · scroll up or down to fill"), progress, UiPalette.PrimaryBorder,
                    T("在选区内缓慢上下滚动鼠标滚轮；滚动后稍等片刻，内容会自动拼接", "Slowly scroll the mouse wheel inside the selection; wait briefly after each scroll for stitching"), null);
            }
            Action ignored;
            SetAction(primaryButton, T("完成并预览", "Finish and preview"), onFinish, ButtonStyleToken.Primary, true, true, T("停止采集并把已补齐的内容送入长图预览", "Stop capturing and preview the filled screenshot"), out ignored);
            primaryAction = ignored;
            SetAction(secondaryButton, "", null, ButtonStyleToken.Neutral, false, false, null, out ignored);
            secondaryAction = ignored;
            SetAction(tertiaryButton, T("取消", "Cancel"), onCancelRequested, ButtonStyleToken.Quiet, true, true, T("请求取消本次长截屏 (Esc)", "Request to cancel this capture (Esc)"), out ignored);
            tertiaryAction = ignored;
            SetAction(quaternaryButton, "", null, ButtonStyleToken.Quiet, false, false, null, out ignored);
            quaternaryAction = ignored;
            LayoutButtons();
            try { this.ActiveControl = null; } catch { }
        }

        public void ShowGenerating(LongEndReason reason, int screens, int capturedHeight)
        {
            phase = LongControlsPhase.Generating;
            SetCompact(true);
            string title;
            Color dotColor = UiPalette.PrimaryBorder;
            if (reason == LongEndReason.AutoBottom)
            {
                title = T("已到达页面底部，正在生成预览…", "Reached the bottom; building preview…");
                dotColor = UiPalette.Success;
            }
            else if (reason == LongEndReason.LimitReached)
            {
                title = T("已达单次上限，正在生成预览…", "Limit reached; building preview…");
                dotColor = UiPalette.Warning;
            }
            else title = T("正在生成长图…", "Building long screenshot…");
            string meta = T("共 " + screens + " 屏 · 约 " + N(capturedHeight) + " px", screens + (screens == 1 ? " screen" : " screens") + " · about " + N(capturedHeight) + " px");
            SetHeader(title, meta, dotColor, null, null);
            Action a, b, c, d;
            SetAction(primaryButton, "", null, ButtonStyleToken.Primary, false, false, null, out a);
            SetAction(secondaryButton, "", null, ButtonStyleToken.Neutral, false, false, null, out b);
            SetAction(tertiaryButton, "", null, ButtonStyleToken.Quiet, false, false, null, out c);
            SetAction(quaternaryButton, "", null, ButtonStyleToken.Quiet, false, false, null, out d);
            primaryAction = secondaryAction = tertiaryAction = quaternaryAction = null;
        }

        public void UpdateProgress(string progress, bool canFinish)
        {
            if (this.IsDisposed) return;
            if (phase == LongControlsPhase.Manual)
            {
                metaLabel.Text = progress ?? "";
                toolTip.SetToolTip(metaLabel, metaLabel.Text);
                return;
            }
            if (phase != LongControlsPhase.Scrolling && phase != LongControlsPhase.Paused) return;
            metaLabel.Text = progress ?? "";
            toolTip.SetToolTip(metaLabel, metaLabel.Text);
            secondaryButton.Enabled = canFinish;
            StyleButton(secondaryButton, ActionStyle.Neutral, canFinish);
            secondaryAction = canFinish ? onFinish : null;
        }

        public void ShowError(string title, string guidance)
        {
            phase = LongControlsPhase.Error;
            SetCompact(false);
            SetHeader(title, guidance, UiPalette.Warning, guidance, guidance);
            Action ignored;
            SetAction(primaryButton, T("重新框选", "Select again"), onReselect, ButtonStyleToken.Primary, true, true, T("回到选区，重新框选可滚动的内容 (Enter)", "Return to selection and choose the scrollable area again (Enter)"), out ignored);
            primaryAction = ignored;
            SetAction(secondaryButton, "", null, ButtonStyleToken.Neutral, false, false, null, out ignored);
            secondaryAction = ignored;
            SetAction(tertiaryButton, T("取消", "Cancel"), onCancelRequested, ButtonStyleToken.Quiet, true, true, T("退出长截屏 (Esc)", "Exit scrolling capture (Esc)"), out ignored);
            tertiaryAction = ignored;
            SetAction(quaternaryButton, "", null, ButtonStyleToken.Quiet, false, false, null, out ignored);
            quaternaryAction = ignored;
            LayoutButtons();
            try { if (this.Visible) this.Activate(); } catch { }
            FocusPrimary();
        }

        public void ShowCancelConfirm(int screens)
        {
            phase = LongControlsPhase.ConfirmCancel;
            SetCompact(false);
            string meta = T("已捕获 " + screens + " 屏，放弃后不会生成图片", "Captured " + screens + (screens == 1 ? " screen" : " screens") + "; nothing will be generated");
            SetHeader(T("放弃本次长截屏？", "Discard this scrolling capture?"), meta, UiPalette.Warning, meta, meta);
            Action ignored;
            SetAction(primaryButton, T("继续截取", "Keep capturing"), onCancelAborted, ButtonStyleToken.Primary, true, true, T("返回长截屏并继续 (Esc)", "Return to scrolling capture (Esc)"), out ignored);
            primaryAction = ignored;
            SetAction(secondaryButton, "", null, ButtonStyleToken.Neutral, false, false, null, out ignored);
            secondaryAction = ignored;
            SetAction(tertiaryButton, T("放弃截屏", "Discard"), onCancelConfirmed, ButtonStyleToken.Danger, true, true, T("丢弃已捕获内容并退出", "Discard captured content and exit"), out ignored);
            tertiaryAction = ignored;
            SetAction(quaternaryButton, "", null, ButtonStyleToken.Quiet, false, false, null, out ignored);
            quaternaryAction = ignored;
            LayoutButtons();
            FocusPrimary();
        }

        private void FocusPrimary()
        {
            try { if (this.Visible && primaryButton.Visible && primaryButton.Enabled) primaryButton.Focus(); } catch { }
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            FocusPrimary();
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

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try { excludedFromCapture = NativeMethods.SetWindowDisplayAffinity(this.Handle, NativeMethods.WDA_EXCLUDEFROMCAPTURE); }
            catch { excludedFromCapture = false; }
            InstallKeyboardHook();
        }

        private void InstallKeyboardHook()
        {
            if (keyboardHook != IntPtr.Zero || this.IsDisposed) return;
            try
            {
                keyboardHook = NativeMethods.SetWindowsHookEx(NativeMethods.WH_KEYBOARD_LL, keyboardProc, NativeMethods.GetModuleHandle(null), 0);
            }
            catch { keyboardHook = IntPtr.Zero; }
        }

        private void UninstallKeyboardHook()
        {
            heldShortcutKeys.Clear();
            if (keyboardHook == IntPtr.Zero) return;
            try { NativeMethods.UnhookWindowsHookEx(keyboardHook); } catch { }
            keyboardHook = IntPtr.Zero;
        }

        private bool HandleGlobalShortcut(int vk)
        {
            if (phase == LongControlsPhase.Generating) return true;
            if (vk == NativeMethods.VK_ESCAPE)
            {
                if (phase == LongControlsPhase.ConfirmCancel)
                {
                    if (onCancelAborted != null) onCancelAborted();
                }
                else if (onCancelRequested != null) onCancelRequested();
                return true;
            }
            if (vk == NativeMethods.VK_SPACE)
            {
                if (phase == LongControlsPhase.Scrolling || phase == LongControlsPhase.Paused)
                {
                    if (onTogglePause != null) onTogglePause();
                    return true;
                }
                if (phase == LongControlsPhase.Preparing)
                {
                    if (onStartManual != null) onStartManual();
                    return true;
                }
                if (phase == LongControlsPhase.ConfirmCancel)
                {
                    if (onCancelAborted != null) onCancelAborted();
                    return true;
                }
                if (phase == LongControlsPhase.Error)
                {
                    if (onReselect != null) onReselect();
                    return true;
                }
            }
            return false;
        }

        private IntPtr KeyboardHookProc(int nCode, IntPtr wParam, IntPtr lParam)
        {
            try
            {
                if (nCode >= 0)
                {
                    int message = wParam.ToInt32();
                    bool isDown = message == NativeMethods.WM_KEYDOWN || message == NativeMethods.WM_SYSKEYDOWN;
                    bool isUp = message == NativeMethods.WM_KEYUP || message == NativeMethods.WM_SYSKEYUP;
                    if (isDown || isUp)
                    {
                        NativeMethods.KBDLLHOOKSTRUCT info = (NativeMethods.KBDLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(NativeMethods.KBDLLHOOKSTRUCT));
                        int vk = (int)info.vkCode;
                        if (vk == NativeMethods.VK_ESCAPE || vk == NativeMethods.VK_SPACE)
                        {
                            bool alreadyHeld = heldShortcutKeys.Contains(vk);
                            bool shouldCapture = alreadyHeld || vk == NativeMethods.VK_ESCAPE || (vk == NativeMethods.VK_SPACE && phase != LongControlsPhase.Manual);
                            if (isUp)
                            {
                                if (heldShortcutKeys.Remove(vk)) return (IntPtr)1;
                            }
                            else if (shouldCapture)
                            {
                                if (!alreadyHeld) { heldShortcutKeys.Add(vk); HandleGlobalShortcut(vk); }
                                return (IntPtr)1;
                            }
                        }
                    }
                }
            }
            catch { }
            return NativeMethods.CallNextHookEx(keyboardHook, nCode, wParam, lParam);
        }

        public void PositionNear(Rectangle selectionScreen, Rectangle monitorBounds)
        {
            anchorSelection = selectionScreen;
            anchorMonitor = monitorBounds;
            hasAnchor = true;
            Reposition();
        }

        private static int Clamp(int value, int min, int max)
        {
            if (max < min) return min;
            return Math.Max(min, Math.Min(max, value));
        }

        private void Reposition()
        {
            if (!hasAnchor) return;
            int w = this.Width, h = this.Height;
            int gap = Math.Max(6, (int)(8 * uiScale));
            int margin = Math.Max(6, (int)(8 * uiScale));
            Rectangle sel = anchorSelection, mon = anchorMonitor;
            int minX = mon.Left + margin, maxX = Math.Max(minX, mon.Right - w - margin);
            int minY = mon.Top + margin, maxY = Math.Max(minY, mon.Bottom - h - margin);
            int centeredX = Clamp(sel.Left + (sel.Width - w) / 2, minX, maxX);
            int x = centeredX, y = minY;
            bool outside = false;
            if (sel.Bottom + gap + h <= mon.Bottom - margin)
            {
                x = centeredX; y = sel.Bottom + gap; outside = true;
            }
            else if (sel.Top - gap - h >= mon.Top + margin)
            {
                x = centeredX; y = sel.Top - gap - h; outside = true;
            }
            else if (sel.Right + gap + w <= mon.Right - margin)
            {
                x = sel.Right + gap;
                y = Clamp(sel.Top + (sel.Height - h) / 2, minY, maxY);
                outside = true;
            }
            else if (sel.Left - gap - w >= mon.Left + margin)
            {
                x = sel.Left - gap - w;
                y = Clamp(sel.Top + (sel.Height - h) / 2, minY, maxY);
                outside = true;
            }
            if (!outside)
            {
                // No room outside the selection (for example a full-screen selection): pin the
                // card to the nearest edge. On Windows 10 2004+ it is excluded from capture, so it
                // stays readable without a hide/show flicker loop.
                x = centeredX;
                y = minY;
            }
            placedOutsideSelection = outside;
            this.Location = new Point(x, y);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (phase == LongControlsPhase.Generating) return true;
            if (keyData == Keys.Escape)
            {
                if (phase == LongControlsPhase.ConfirmCancel)
                {
                    if (onCancelAborted != null) onCancelAborted();
                }
                else if (onCancelRequested != null) onCancelRequested();
                return true;
            }
            if (keyData == Keys.Space)
            {
                if (phase == LongControlsPhase.Scrolling || phase == LongControlsPhase.Paused)
                {
                    if (onTogglePause != null) onTogglePause();
                    return true;
                }
                if (phase == LongControlsPhase.Preparing)
                {
                    if (onStartManual != null) onStartManual();
                    return true;
                }
            }
            if (keyData == Keys.Enter && (phase == LongControlsPhase.Preparing || phase == LongControlsPhase.Error || phase == LongControlsPhase.ConfirmCancel))
            {
                if (!(this.ActiveControl is Button) && primaryAction != null) primaryAction();
                else return base.ProcessCmdKey(ref msg, keyData);
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        public void CloseSilently()
        {
            closingInternal = true;
            if (!this.IsDisposed) this.Close();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!closingInternal)
            {
                // The card has no title bar, but Alt+F4 or a task-level close request should behave
                // like Cancel instead of destroying the capture session silently.
                e.Cancel = true;
                if (onCancelRequested != null) onCancelRequested();
                return;
            }
            base.OnFormClosing(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { UninstallKeyboardHook(); try { toolTip.Dispose(); } catch { } }
            base.Dispose(disposing);
        }

        // Read-only hooks used by native self-tests and the helper coordinator.
        internal LongControlsPhase PhaseForTest { get { return phase; } }
        internal bool PlacedOutsideSelectionForTest { get { return placedOutsideSelection; } }
        internal bool ExcludedFromCapture { get { return excludedFromCapture; } }
        internal bool KeyboardHookInstalledForTest { get { return keyboardHook != IntPtr.Zero; } }
        internal string TitleForTest { get { return titleLabel.Text; } }
        internal string MetaForTest { get { return metaLabel.Text; } }
        internal string PrimaryTextForTest { get { return primaryButton.Text; } }
        internal string SecondaryTextForTest { get { return secondaryButton.Text; } }
        internal string TertiaryTextForTest { get { return tertiaryButton.Text; } }
        internal bool PrimaryVisibleForTest { get { return primaryButton.Visible; } }
        internal bool SecondaryVisibleForTest { get { return secondaryButton.Visible; } }
        internal bool SecondaryEnabledForTest { get { return secondaryButton.Enabled; } }
        internal bool TertiaryVisibleForTest { get { return tertiaryButton.Visible; } }
        internal bool QuaternaryVisibleForTest { get { return quaternaryButton.Visible; } }
        internal int PrimaryHeightForTest { get { return primaryButton.Height; } }
        internal Rectangle PrimaryBoundsForTest { get { return primaryButton.Bounds; } }
        internal Rectangle SecondaryBoundsForTest { get { return secondaryButton.Bounds; } }
        internal Rectangle TertiaryBoundsForTest { get { return tertiaryButton.Bounds; } }
        internal Rectangle QuaternaryBoundsForTest { get { return quaternaryButton.Bounds; } }
        internal float UiScaleForTest { get { return uiScale; } }
        internal void ClickPrimaryForTest() { if (primaryButton.Enabled) primaryButton.PerformClick(); }
        internal void ClickSecondaryForTest() { if (secondaryButton.Visible && secondaryButton.Enabled) secondaryButton.PerformClick(); }
        internal void ClickTertiaryForTest() { if (tertiaryButton.Visible && tertiaryButton.Enabled) tertiaryButton.PerformClick(); }
        internal void ClickQuaternaryForTest() { if (quaternaryButton.Visible && quaternaryButton.Enabled) quaternaryButton.PerformClick(); }
        internal bool HandleKeyForTest(Keys keyData)
        {
            Message msg = Message.Create(this.Handle, 0, IntPtr.Zero, IntPtr.Zero);
            return ProcessCmdKey(ref msg, keyData);
        }
    }
}
