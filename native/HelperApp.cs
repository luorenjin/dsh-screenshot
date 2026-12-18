using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace DshScreenshot
{
    internal sealed class MessageControl : Control
    {
        public Action<Message> MessageReceived;
        protected override void WndProc(ref Message m)
        {
            if (MessageReceived != null) MessageReceived(m);
            base.WndProc(ref m);
        }
    }

    internal sealed class CaptureSession
    {
        public string Id;
        public string Mode;
        public string Origin;
        public Rectangle MonitorBounds;
        public Rectangle SelectionScreen;
        public Bitmap Frozen;
        public IntPtr ForegroundBefore;
        public IntPtr TargetWindow;
        public string TempDir;
        public string State;
        public string Warning;
        public string WarningCode;
        public SelectionOverlayForm Overlay;
        public AnnotationEditorForm Editor;
        public LongControlsForm Bar;
        public LongPreviewForm Preview;
        public bool PreviewUnavailable;
        public WheelInputWatcher WheelWatcher;
        public Thread Worker;
        public Bitmap LongInitial;
        public Rectangle LongRegion;
        public bool LongStarted;
        public bool LongManual;
        public bool LongWorkerDone;
        public bool CancelConfirmPending;
        public bool PausedBeforeConfirm;
        public int LongFramesCaptured;
        public int LongCapturedHeight;
        public volatile bool PauseRequested;
        public volatile bool FinishRequested;
        public volatile bool CancelRequested;
        public ManualResetEventSlim ResumeEvent = new ManualResetEventSlim(true);
        public bool CleanupDone;
    }

    public sealed class HelperApp
    {
        private readonly MessageControl ui;
        private readonly JavaScriptSerializer serializer = new JavaScriptSerializer();
        private readonly object outputLock = new object();
        private readonly StreamWriter output;
        private readonly Dictionary<string, string> args;
        private readonly int parentPid;
        private readonly int dshPid;
        private readonly string dshExe;
        private readonly string tempRoot;
        private readonly bool chinese;
        private string oversizedDir;
        private string lastMode = CaptureModes.Rectangle;
        private ImageLimits limits = new ImageLimits();
        private HotkeySpec currentHotkey;
        private bool hotkeyRegistered;
        private string hotkeyConflict;
        private int activeHotkeyId;
        private int nextTryHotkeyId = 2;
        private CaptureSession session;
        private bool shuttingDown;
        private readonly Random rng = new Random();
        private readonly System.Threading.Timer parentTimer;

        public HelperApp(string[] rawArgs)
        {
            serializer.MaxJsonLength = Int32.MaxValue;
            chinese = System.Globalization.CultureInfo.CurrentUICulture.Name.StartsWith("zh", StringComparison.OrdinalIgnoreCase);
            args = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < rawArgs.Length; i++)
            {
                if (rawArgs[i].StartsWith("--") && i + 1 < rawArgs.Length)
                {
                    args[rawArgs[i].Substring(2)] = rawArgs[i + 1];
                    i++;
                }
            }
            parentPid = GetIntArg("parent-pid", Process.GetCurrentProcess().Id);
            dshPid = GetIntArg("dsh-pid", parentPid);
            dshExe = GetArg("dsh-exe", "");
            tempRoot = GetArg("temp-root", Path.Combine(Path.GetTempPath(), "dsh-screenshot", parentPid.ToString()));
            oversizedDir = GetArg("oversized-dir", Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "DSH Screenshots"));
            lastMode = GetArg("last-mode", CaptureModes.Rectangle);
            if (!CaptureModes.IsValid(lastMode)) lastMode = CaptureModes.Rectangle;
            Directory.CreateDirectory(tempRoot);
            output = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false));
            output.AutoFlush = true;
            ui = new MessageControl();
            ui.MessageReceived = OnUiMessage;
            IntPtr handle = ui.Handle;
            RegisterInitialHotkey(GetArg("hotkey", "Alt+A"));
            EmitReady();
            Thread reader = new Thread(ReadLoop);
            reader.IsBackground = true;
            reader.Start();
            parentTimer = new System.Threading.Timer(CheckParent, null, 2500, 2500);
        }

        public void Run()
        {
            Application.Run(new ApplicationContext());
        }

        private string GetArg(string name, string fallback)
        {
            string value;
            return args.TryGetValue(name, out value) && value != null ? value : fallback;
        }

        private int GetIntArg(string name, int fallback)
        {
            int value;
            return Int32.TryParse(GetArg(name, ""), out value) ? value : fallback;
        }

        private string T(string zh, string en) { return chinese ? zh : en; }

        private void CheckParent(object state)
        {
            if (shuttingDown) return;
            try
            {
                Process p = Process.GetProcessById(parentPid);
                if (p.HasExited) throw new InvalidOperationException("parent exited");
            }
            catch
            {
                try { if (!ui.IsDisposed) ui.BeginInvoke(new Action(Shutdown)); } catch { }
            }
        }

        private void ReadLoop()
        {
            try
            {
                using (StreamReader reader = new StreamReader(Console.OpenStandardInput(), new UTF8Encoding(false)))
                {
                    string line;
                    while ((line = reader.ReadLine()) != null)
                    {
                        string captured = line;
                        try { if (!ui.IsDisposed) ui.BeginInvoke(new Action(delegate { HandleCommand(captured); })); } catch { return; }
                    }
                }
            }
            catch { }
            try { if (!ui.IsDisposed) ui.BeginInvoke(new Action(Shutdown)); } catch { }
        }

        private void WriteEvent(Dictionary<string, object> ev)
        {
            string line = serializer.Serialize(ev);
            lock (outputLock)
            {
                try { output.WriteLine(line); output.Flush(); } catch { }
            }
        }

        private void SendError(string captureId, string code, string message)
        {
            Dictionary<string, object> ev = new Dictionary<string, object>();
            ev["type"] = "error";
            if (!String.IsNullOrEmpty(captureId)) ev["captureId"] = captureId;
            ev["code"] = code;
            ev["message"] = message ?? code;
            WriteEvent(ev);
        }

        private void RegisterInitialHotkey(string raw)
        {
            string code, message;
            HotkeySpec spec = HotkeyParser.Parse(raw, out code, out message);
            if (spec == null)
            {
                hotkeyRegistered = false;
                hotkeyConflict = message;
                return;
            }
            currentHotkey = spec;
            bool ok = NativeMethods.RegisterHotKey(ui.Handle, 1, spec.Modifiers(), spec.VirtualKey);
            if (ok) { hotkeyRegistered = true; activeHotkeyId = 1; hotkeyConflict = null; }
            else
            {
                int err = Marshal.GetLastWin32Error();
                hotkeyRegistered = false;
                hotkeyConflict = "RegisterHotKey failed (Win32 " + err + (err == 1409 ? ": already in use by another program" : "") + ")";
            }
        }

        private Dictionary<string, object> HotkeyStateObject()
        {
            Dictionary<string, object> hk = new Dictionary<string, object>();
            hk["accelerator"] = currentHotkey != null ? currentHotkey.Canonical : "";
            hk["registered"] = hotkeyRegistered;
            if (!hotkeyRegistered && hotkeyConflict != null)
            {
                Dictionary<string, object> err = new Dictionary<string, object>();
                err["code"] = "HOTKEY_CONFLICT";
                err["message"] = hotkeyConflict;
                hk["error"] = err;
            }
            return hk;
        }

        private void EmitReady()
        {
            Dictionary<string, object> ev = new Dictionary<string, object>();
            ev["type"] = "ready";
            ev["helperVersion"] = "0.1.0";
            Dictionary<string, object> hk = new Dictionary<string, object>();
            hk["registered"] = hotkeyRegistered;
            if (!hotkeyRegistered && hotkeyConflict != null)
            {
                Dictionary<string, object> err = new Dictionary<string, object>();
                err["code"] = "HOTKEY_CONFLICT";
                err["message"] = hotkeyConflict;
                hk["error"] = err;
            }
            ev["hotkey"] = hk;
            WriteEvent(ev);
        }

        private void EmitHotkeyState()
        {
            Dictionary<string, object> ev = new Dictionary<string, object>();
            ev["type"] = "hotkeyState";
            ev["accelerator"] = currentHotkey != null ? currentHotkey.Canonical : "";
            ev["registered"] = hotkeyRegistered;
            ev["conflict"] = hotkeyRegistered ? null : hotkeyConflict;
            WriteEvent(ev);
        }

        private void OnUiMessage(Message m)
        {
            if (m.Msg == NativeMethods.WM_HOTKEY)
            {
                try { HandleHotkey(); } catch { }
            }
        }

        private void HandleHotkey()
        {
            if (shuttingDown || session != null) return;
            int nonce = rng.Next(0x100000, 0x7fffffff);
            string id = "h-" + Process.GetCurrentProcess().Id + "-" + DateTime.UtcNow.Ticks.ToString("x") + "-" + nonce.ToString("x");
            BeginCapture(lastMode, id, "hotkey");
        }

        private static Dictionary<string, object> ToDict(object value)
        {
            return value as Dictionary<string, object>;
        }

        private static string Str(Dictionary<string, object> d, string key, string fallback)
        {
            if (d == null) return fallback;
            object v;
            if (!d.TryGetValue(key, out v) || v == null) return fallback;
            return v.ToString();
        }

        private static int IntValue(Dictionary<string, object> d, string key, int fallback)
        {
            if (d == null) return fallback;
            object v;
            if (!d.TryGetValue(key, out v) || v == null) return fallback;
            try { return Convert.ToInt32(v); } catch { return fallback; }
        }

        private static long LongValue(Dictionary<string, object> d, string key, long fallback)
        {
            if (d == null) return fallback;
            object v;
            if (!d.TryGetValue(key, out v) || v == null) return fallback;
            try { return Convert.ToInt64(v); } catch { return fallback; }
        }

        private static bool BoolValue(Dictionary<string, object> d, string key, bool fallback)
        {
            if (d == null) return fallback;
            object v;
            if (!d.TryGetValue(key, out v) || v == null) return fallback;
            try { return Convert.ToBoolean(v); } catch { return fallback; }
        }

        private void HandleCommand(string line)
        {
            if (shuttingDown) return;
            Dictionary<string, object> command;
            try { command = ToDict(serializer.DeserializeObject(line)); } catch { return; }
            if (command == null) return;
            string type = Str(command, "type", "");
            if (type == "configure") HandleConfigure(command);
            else if (type == "start")
            {
                string mode = Str(command, "mode", "");
                string id = Str(command, "captureId", "");
                string origin = Str(command, "origin", "dock");
                if (!CaptureModes.IsValid(mode) || !IsValidCaptureId(id)) { SendError(id, "INVALID_SETTING", "Invalid start request"); return; }
                if (session != null) { SendError(id, "CAPTURE_BUSY", "Another screenshot session is active"); return; }
                BeginCapture(mode, id, origin == "dock" ? "dock" : "hotkey");
            }
            else if (type == "cancel")
            {
                string id = Str(command, "captureId", "");
                if (session != null && session.Id == id) CancelSessionFromHost(session);
            }
            else if (type == "chooseDirectory") HandleChooseDirectory(command);
            else if (type == "shutdown") Shutdown();
        }

        private static bool IsValidCaptureId(string id)
        {
            if (String.IsNullOrEmpty(id) || id.Length < 8 || id.Length > 80) return false;
            for (int i = 0; i < id.Length; i++)
            {
                char c = id[i];
                bool ok = (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '_' || c == '-';
                if (!ok) return false;
            }
            return true;
        }

        private string ValidateDirectory(string input, out string code, out string message)
        {
            code = null; message = null;
            if (String.IsNullOrWhiteSpace(input)) { code = "INVALID_SETTING"; message = "Folder path is empty"; return null; }
            string trimmed = input.Trim();
            if (trimmed.StartsWith("\\\\") || trimmed.StartsWith("//")) { code = "INVALID_SETTING"; message = "Network paths are not accepted"; return null; }
            if (trimmed.Length < 3 || !Char.IsLetter(trimmed[0]) || trimmed[1] != ':' || (trimmed[2] != '\\' && trimmed[2] != '/')) { code = "INVALID_SETTING"; message = "Folder path must be an absolute local path"; return null; }
            try
            {
                string full = Path.GetFullPath(trimmed);
                Directory.CreateDirectory(full);
                string probe = Path.Combine(full, ".dsh-screenshot-write-probe-" + Process.GetCurrentProcess().Id + "-" + Guid.NewGuid().ToString("N") + ".tmp");
                using (FileStream fs = new FileStream(probe, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    byte[] token = Encoding.ASCII.GetBytes("probe");
                    fs.Write(token, 0, token.Length);
                }
                File.Delete(probe);
                if (full.Length > 3) full = full.TrimEnd('\\');
                return full;
            }
            catch (Exception ex) { code = "DIRECTORY_NOT_WRITABLE"; message = ex.Message; return null; }
        }

        private void HandleConfigure(Dictionary<string, object> cmd)
        {
            string requestId = Str(cmd, "requestId", "");
            string candidateDir = Str(cmd, "oversizedDirectory", oversizedDir);
            string dirErrorCode, dirErrorMessage;
            string validDir = ValidateDirectory(candidateDir, out dirErrorCode, out dirErrorMessage);
            if (validDir == null)
            {
                Dictionary<string, object> reply = new Dictionary<string, object>();
                reply["type"] = "configured";
                reply["requestId"] = requestId;
                reply["ok"] = false;
                reply["registered"] = hotkeyRegistered;
                Dictionary<string, object> err = new Dictionary<string, object>();
                err["code"] = dirErrorCode; err["message"] = dirErrorMessage;
                reply["error"] = err;
                WriteEvent(reply);
                return;
            }
            string rawHotkey = Str(cmd, "hotkey", currentHotkey != null ? currentHotkey.Canonical : "Alt+A");
            string code, message;
            HotkeySpec spec = HotkeyParser.Parse(rawHotkey, out code, out message);
            if (spec == null)
            {
                Dictionary<string, object> reply = new Dictionary<string, object>();
                reply["type"] = "configured"; reply["requestId"] = requestId; reply["ok"] = false; reply["registered"] = hotkeyRegistered;
                Dictionary<string, object> err = new Dictionary<string, object>();
                err["code"] = "HOTKEY_INVALID"; err["message"] = message;
                reply["error"] = err;
                WriteEvent(reply);
                return;
            }
            bool sameRegistered = currentHotkey != null && currentHotkey.Canonical == spec.Canonical && hotkeyRegistered;
            if (!sameRegistered)
            {
                int tryId = nextTryHotkeyId;
                bool ok = NativeMethods.RegisterHotKey(ui.Handle, tryId, spec.Modifiers(), spec.VirtualKey);
                if (!ok)
                {
                    int winErr = Marshal.GetLastWin32Error();
                    string errorCode = winErr == 1409 ? "HOTKEY_CONFLICT" : "HOTKEY_INVALID";
                    string errorMessage = "RegisterHotKey failed (Win32 " + winErr + ")" + (winErr == 1409 ? ": combination is already in use by another program" : "");
                    Dictionary<string, object> reply = new Dictionary<string, object>();
                    reply["type"] = "configured"; reply["requestId"] = requestId; reply["ok"] = false; reply["registered"] = hotkeyRegistered;
                    Dictionary<string, object> err = new Dictionary<string, object>();
                    err["code"] = errorCode; err["message"] = errorMessage;
                    reply["error"] = err;
                    WriteEvent(reply);
                    return;
                }
                if (hotkeyRegistered && activeHotkeyId != 0) NativeMethods.UnregisterHotKey(ui.Handle, activeHotkeyId);
                activeHotkeyId = tryId;
                nextTryHotkeyId = tryId == 1 ? 2 : 1;
                currentHotkey = spec;
                hotkeyRegistered = true;
                hotkeyConflict = null;
                EmitHotkeyState();
            }
            oversizedDir = validDir;
            if (cmd.ContainsKey("lastMode"))
            {
                string lm = Str(cmd, "lastMode", lastMode);
                if (CaptureModes.IsValid(lm)) lastMode = lm;
            }
            Dictionary<string, object> limitsDict = ToDict(cmd.ContainsKey("imageLimits") ? cmd["imageLimits"] : null);
            if (limitsDict != null)
            {
                ImageLimits runtime = new ImageLimits();
                runtime.MaxPixels = LongValue(limitsDict, "maxPixels", 4194304L);
                runtime.MaxDimension = IntValue(limitsDict, "maxDimension", 8192);
                runtime.MaxBytes = LongValue(limitsDict, "maxBytes", 4194304L);
                runtime.MaxImagesPerMessage = IntValue(limitsDict, "maxImagesPerMessage", 20);
                runtime.MaxMessageImageBytes = LongValue(limitsDict, "maxMessageImageBytes", 20L * 4194304L);
                limits = ImageLimits.Effective(runtime);
            }
            Dictionary<string, object> okReply = new Dictionary<string, object>();
            okReply["type"] = "configured";
            okReply["requestId"] = requestId;
            okReply["ok"] = true;
            okReply["registered"] = true;
            okReply["accelerator"] = spec.Canonical;
            WriteEvent(okReply);
        }

        private void HandleChooseDirectory(Dictionary<string, object> cmd)
        {
            string requestId = Str(cmd, "requestId", "");
            Dictionary<string, object> reply = new Dictionary<string, object>();
            reply["type"] = "directoryChosen";
            reply["requestId"] = requestId;
            if (session != null) { reply["cancelled"] = true; WriteEvent(reply); return; }
            string current = Str(cmd, "current", oversizedDir);
            using (FolderBrowserDialog dialog = new FolderBrowserDialog())
            {
                dialog.Description = T("选择超长原图保存目录", "Choose a folder for oversized original screenshots");
                dialog.ShowNewFolderButton = true;
                if (Directory.Exists(current)) dialog.SelectedPath = current;
                if (dialog.ShowDialog() == DialogResult.OK && !String.IsNullOrEmpty(dialog.SelectedPath))
                {
                    reply["path"] = dialog.SelectedPath;
                }
                else reply["cancelled"] = true;
            }
            WriteEvent(reply);
        }

        private void BeginCapture(string mode, string captureId, string origin)
        {
            if (session != null) { SendError(captureId, "CAPTURE_BUSY", "Another screenshot session is active"); return; }
            Rectangle monitor = NativeMethods.MonitorBoundsFromCursor();
            Bitmap frozen;
            try { frozen = ScreenCapturer.Capture(monitor); }
            catch (CaptureFailure ex) { SendError(captureId, ex.Code, ex.Message); return; }
            catch (Exception ex) { SendError(captureId, "CAPTURE_FAILED", ex.Message); return; }
            CaptureSession s = new CaptureSession();
            s.Id = captureId; s.Mode = mode; s.Origin = origin;
            s.MonitorBounds = monitor; s.Frozen = frozen;
            s.ForegroundBefore = NativeMethods.GetForegroundWindow();
            s.TargetWindow = s.ForegroundBefore;
            s.TempDir = Path.Combine(tempRoot, captureId);
            try { Directory.CreateDirectory(s.TempDir); } catch { }
            session = s;
            if (CaptureModes.IsValid(mode) && origin == "dock") lastMode = mode;
            Dictionary<string, object> started = new Dictionary<string, object>();
            started["type"] = "captureStarted";
            started["captureId"] = captureId;
            started["mode"] = mode;
            started["origin"] = origin;
            WriteEvent(started);
            if (mode == CaptureModes.Fullscreen)
            {
                OpenEditor(s, frozen, false, null);
                return;
            }
            s.State = "selecting";
            SelectionOverlayForm overlay = new SelectionOverlayForm(monitor, frozen, mode,
                delegate(string chosenMode, Rectangle localRect) { HandleSelectionConfirmed(s, chosenMode, localRect); },
                delegate { HandleSelectionCancelled(s); });
            s.Overlay = overlay;
            overlay.Show();
            overlay.Activate();
        }

        private void HandleSelectionCancelled(CaptureSession s)
        {
            if (session != s) return;
            CompleteCancel(s, true);
        }

        private void HandleSelectionConfirmed(CaptureSession s, string mode, Rectangle localRect)
        {
            if (session != s) return;
            if (s.Overlay != null)
            {
                SelectionOverlayForm ov = s.Overlay;
                s.Overlay = null;
                ov.CloseSilently();
                ov.Dispose();
            }
            Rectangle screenRect = new Rectangle(s.MonitorBounds.X + localRect.X, s.MonitorBounds.Y + localRect.Y, localRect.Width, localRect.Height);
            s.SelectionScreen = screenRect;
            Bitmap frozen = s.Frozen;
            s.Frozen = null;
            if (frozen == null) { CompleteFailure(s, "CAPTURE_FAILED", "Frozen frame is missing", true, true); return; }
            if (mode == CaptureModes.Long)
            {
                Bitmap initial = frozen.Clone(screenRect, PixelFormat.Format32bppArgb);
                frozen.Dispose();
                s.State = "long";
                s.LongInitial = initial;
                s.LongRegion = screenRect;
                s.LongStarted = false;
                s.LongManual = false;
                s.LongWorkerDone = false;
                s.CancelConfirmPending = false;
                s.PausedBeforeConfirm = false;
                s.LongFramesCaptured = 1;
                s.LongCapturedHeight = screenRect.Height;
                ShowLongPreparing(s);
                return;
            }
            Bitmap selected;
            try
            {
                selected = frozen.Clone(screenRect, PixelFormat.Format32bppArgb);
                frozen.Dispose();
                if (mode == CaptureModes.Circle) { Bitmap circle = ImageOperations.ApplyCircleMask(selected); selected.Dispose(); selected = circle; }
            }
            catch (Exception ex)
            {
                try { frozen.Dispose(); } catch { }
                CompleteFailure(s, "CAPTURE_FAILED", "Cropping failed: " + ex.Message, false, true);
                return;
            }
            OpenEditor(s, selected, mode == CaptureModes.Circle, null);
        }

        private string CapturedProgress(int screens, int height)
        {
            return T("已捕获 " + screens + " 屏 · 约 " + height.ToString("N0") + " px",
                "Captured " + screens + (screens == 1 ? " screen" : " screens") + " · about " + height.ToString("N0") + " px");
        }

        private string ManualProgress(int screens, int height)
        {
            return T("已补齐 " + screens + " 屏 · 约 " + height.ToString("N0") + " px",
                "Filled " + screens + (screens == 1 ? " screen" : " screens") + " · about " + height.ToString("N0") + " px");
        }

        private void CloseLongBar(CaptureSession s)
        {
            LongControlsForm bar = s.Bar;
            s.Bar = null;
            if (bar == null) return;
            try { bar.CloseSilently(); bar.Dispose(); } catch { }
        }

        private void CloseWheelWatcher(CaptureSession s)
        {
            WheelInputWatcher watcher = s.WheelWatcher;
            s.WheelWatcher = null;
            if (watcher == null) return;
            try { watcher.Dispose(); } catch { }
        }

        private void CloseLongPreview(CaptureSession s)
        {
            CloseWheelWatcher(s);
            LongPreviewForm preview = s.Preview;
            s.Preview = null;
            if (preview == null) return;
            try { preview.Close(); preview.Dispose(); } catch { }
        }

        private void UpdateLongPreview(CaptureSession s, Bitmap previewImage, int viewTop, int viewHeight, int totalHeight)
        {
            if (previewImage == null) return;
            if (session != s || s.State != "long" || s.CancelRequested || s.PreviewUnavailable)
            {
                previewImage.Dispose();
                return;
            }
            if (s.Preview == null || s.Preview.IsDisposed)
            {
                LongPreviewForm created = new LongPreviewForm();
                Rectangle avoid = (s.Bar != null && !s.Bar.IsDisposed) ? s.Bar.Bounds : Rectangle.Empty;
                created.PositionNear(s.LongRegion, s.MonitorBounds, avoid);
                try { created.CreateControl(); } catch { }
                if (created.Bounds.IntersectsWith(s.LongRegion) && !created.ExcludedFromCapture)
                {
                    // We cannot let a visible preview be sampled into the manual/auto frames.
                    try { created.Dispose(); } catch { }
                    previewImage.Dispose();
                    s.PreviewUnavailable = true;
                    return;
                }
                try { created.Show(); }
                catch
                {
                    try { created.Dispose(); } catch { }
                    previewImage.Dispose();
                    s.PreviewUnavailable = true;
                    return;
                }
                s.Preview = created;
            }
            s.Preview.UpdatePreview(previewImage, viewTop, viewHeight, totalHeight);
        }

        private void PostAutoPreview(CaptureSession s, LongCaptureAccumulator acc)
        {
            Bitmap image = null;
            try { image = acc.BuildPreview(LongPreviewForm.PreviewMaxWidth, LongPreviewForm.PreviewMaxHeight); } catch { image = null; }
            if (image == null) return;
            int viewTop = acc.ViewportTop, viewHeight = acc.FrameHeight, totalHeight = acc.TotalHeight;
            PostToUi(delegate { UpdateLongPreview(s, image, viewTop, viewHeight, totalHeight); });
        }

        private void PostManualPreview(CaptureSession s, ManualLongAccumulator acc)
        {
            Bitmap image = null;
            try { image = acc.BuildPreview(LongPreviewForm.PreviewMaxWidth, LongPreviewForm.PreviewMaxHeight); } catch { image = null; }
            if (image == null) return;
            int viewTop = acc.ViewportTop, viewHeight = acc.FrameHeight, totalHeight = acc.TotalHeight;
            PostToUi(delegate { UpdateLongPreview(s, image, viewTop, viewHeight, totalHeight); });
        }

        private void ShowLongPreparing(CaptureSession s)
        {
            if (session != s || s.State != "long") return;
            LongControlsForm bar = new LongControlsForm(
                delegate { StartLongManual(s); },
                delegate { StartLongAuto(s); },
                delegate { TogglePause(s); },
                delegate { RequestLongFinish(s); },
                delegate { ReselectLong(s); },
                delegate { RequestCancelLong(s); },
                delegate { AbortCancelLong(s); },
                delegate { ConfirmCancelLong(s); });
            s.Bar = bar;
            bar.PositionNear(s.LongRegion, s.MonitorBounds);
            bar.ShowPreparing(s.LongRegion.Width, s.LongRegion.Height);
            bar.Show();
        }

        private void StartLongAuto(CaptureSession s)
        {
            if (session != s || s.State != "long" || s.LongStarted || s.LongInitial == null || s.CancelRequested) return;
            s.LongStarted = true;
            s.LongManual = false;
            s.LongWorkerDone = false;
            s.CancelConfirmPending = false;
            s.PauseRequested = false;
            s.FinishRequested = false;
            s.ResumeEvent.Set();
            if (s.Bar != null && !s.Bar.IsDisposed) s.Bar.ShowScrolling(CapturedProgress(1, s.LongRegion.Height), false);
            Bitmap initial = s.LongInitial;
            s.LongInitial = null;
            Rectangle region = s.LongRegion;
            Thread worker = new Thread(delegate() { LongWorker(s, initial, region); });
            worker.IsBackground = true;
            s.Worker = worker;
            worker.Start();
        }

        private void StartLongManual(CaptureSession s)
        {
            if (session != s || s.State != "long" || s.LongStarted || s.LongInitial == null || s.CancelRequested) return;
            if (s.Bar != null && !s.Bar.IsDisposed && s.Bar.Bounds.IntersectsWith(s.LongRegion) && !s.Bar.ExcludedFromCapture)
            {
                // Without capture exclusion a card over the selection would be sampled every poll.
                // Ask for a smaller selection (or use auto mode's temporary hide/show fallback).
                ShowLongProblem(s, "LONG_CONTROL_BLOCKED");
                return;
            }
            s.LongStarted = true;
            s.LongManual = true;
            s.LongWorkerDone = false;
            s.CancelConfirmPending = false;
            s.PauseRequested = false;
            s.FinishRequested = false;
            s.ResumeEvent.Set();
            CloseWheelWatcher(s);
            WheelInputWatcher wheelWatcher = new WheelInputWatcher();
            if (wheelWatcher.Install()) s.WheelWatcher = wheelWatcher;
            else wheelWatcher.Dispose();
            if (s.Bar != null && !s.Bar.IsDisposed) s.Bar.ShowManual(ManualProgress(1, s.LongRegion.Height));
            if (NativeMethods.IsWindow(s.TargetWindow)) NativeMethods.SetForegroundWindow(s.TargetWindow);
            Bitmap initial = s.LongInitial;
            s.LongInitial = null;
            Rectangle region = s.LongRegion;
            Thread worker = new Thread(delegate() { ManualLongWorker(s, initial, region); });
            worker.IsBackground = true;
            s.Worker = worker;
            worker.Start();
        }

        private void TogglePause(CaptureSession s)
        {
            if (session != s || s.State != "long" || !s.LongStarted || s.LongManual || s.LongWorkerDone || s.CancelConfirmPending) return;
            s.PauseRequested = !s.PauseRequested;
            if (s.PauseRequested) s.ResumeEvent.Reset(); else s.ResumeEvent.Set();
            if (s.Bar != null && !s.Bar.IsDisposed)
            {
                string progress = CapturedProgress(s.LongFramesCaptured, s.LongCapturedHeight);
                bool canFinish = s.LongFramesCaptured > 1;
                if (s.PauseRequested) s.Bar.ShowPaused(progress, canFinish);
                else s.Bar.ShowScrolling(progress, canFinish);
            }
        }

        private void RequestLongFinish(CaptureSession s)
        {
            if (session != s || s.State != "long" || !s.LongStarted || s.LongWorkerDone) return;
            if (!s.LongManual && s.LongFramesCaptured <= 1) return;
            s.FinishRequested = true;
            s.ResumeEvent.Set();
            if (s.Bar != null && !s.Bar.IsDisposed) s.Bar.ShowGenerating(LongEndReason.UserFinished, s.LongFramesCaptured, s.LongCapturedHeight);
        }

        private void RequestCancelLong(CaptureSession s)
        {
            if (session != s || s.State != "long") return;
            if (s.LongWorkerDone || !s.LongStarted || s.LongFramesCaptured <= 1)
            {
                s.CancelRequested = true;
                s.ResumeEvent.Set();
                if (s.LongWorkerDone || !s.LongStarted) CompleteCancel(s, true);
                return;
            }
            if (s.CancelConfirmPending) return;
            s.CancelConfirmPending = true;
            s.PausedBeforeConfirm = s.PauseRequested;
            s.PauseRequested = true;
            s.ResumeEvent.Reset();
            if (s.Bar != null && !s.Bar.IsDisposed) s.Bar.ShowCancelConfirm(s.LongFramesCaptured);
        }

        private void AbortCancelLong(CaptureSession s)
        {
            if (session != s || !s.CancelConfirmPending) return;
            s.CancelConfirmPending = false;
            bool wasPaused = s.PausedBeforeConfirm;
            if (s.LongManual)
            {
                s.PauseRequested = false;
                s.ResumeEvent.Set();
                if (s.Bar != null && !s.Bar.IsDisposed) s.Bar.ShowManual(ManualProgress(s.LongFramesCaptured, s.LongCapturedHeight));
                return;
            }
            if (!wasPaused)
            {
                s.PauseRequested = false;
                s.ResumeEvent.Set();
            }
            if (s.Bar != null && !s.Bar.IsDisposed)
            {
                string progress = CapturedProgress(s.LongFramesCaptured, s.LongCapturedHeight);
                bool canFinish = s.LongFramesCaptured > 1;
                if (wasPaused) s.Bar.ShowPaused(progress, canFinish);
                else s.Bar.ShowScrolling(progress, canFinish);
            }
        }

        private void ConfirmCancelLong(CaptureSession s)
        {
            if (session != s) return;
            s.CancelConfirmPending = false;
            s.CancelRequested = true;
            s.ResumeEvent.Set();
            CloseLongBar(s);
            if (s.LongWorkerDone || !s.LongStarted) CompleteCancel(s, true);
        }

        private void ReselectLong(CaptureSession s)
        {
            if (session != s || s.State != "long" || s.CancelConfirmPending) return;
            if (s.LongStarted && !s.LongWorkerDone) return;
            CloseLongBar(s);
            CloseLongPreview(s);
            s.PreviewUnavailable = false;
            if (s.LongInitial != null) { try { s.LongInitial.Dispose(); } catch { } s.LongInitial = null; }
            s.LongStarted = false;
            s.LongManual = false;
            s.LongWorkerDone = false;
            s.PauseRequested = false;
            s.FinishRequested = false;
            s.CancelConfirmPending = false;
            s.LongFramesCaptured = 0;
            s.LongCapturedHeight = 0;
            s.State = "reselecting";
            // Let the topmost card disappear and the desktop repaint before freezing the next frame.
            ThreadPool.QueueUserWorkItem(delegate
            {
                Thread.Sleep(140);
                PostToUi(delegate { ShowReselection(s); });
            });
        }

        private void ShowReselection(CaptureSession s)
        {
            if (session != s || s.State != "reselecting") return;
            if (s.CancelRequested) { CompleteCancel(s, false); return; }
            Bitmap frozen;
            try { frozen = ScreenCapturer.Capture(s.MonitorBounds); }
            catch (CaptureFailure ex) { CompleteFailure(s, ex.Code, ex.Message, false, true); return; }
            catch (Exception ex) { CompleteFailure(s, "CAPTURE_FAILED", ex.Message, false, true); return; }
            if (session != s) { frozen.Dispose(); return; }
            s.Frozen = frozen;
            s.State = "selecting";
            SelectionOverlayForm overlay = new SelectionOverlayForm(s.MonitorBounds, frozen, CaptureModes.Long,
                delegate(string chosenMode, Rectangle localRect) { HandleSelectionConfirmed(s, chosenMode, localRect); },
                delegate { HandleSelectionCancelled(s); });
            s.Overlay = overlay;
            overlay.Show();
            overlay.Activate();
        }

        private void CancelSessionFromHost(CaptureSession s)
        {
            if (session != s) return;
            s.CancelRequested = true;
            s.ResumeEvent.Set();
            if (s.State == "selecting" && s.Overlay != null)
            {
                SelectionOverlayForm ov = s.Overlay; s.Overlay = null;
                ov.CloseSilently(); ov.Dispose();
                CompleteCancel(s, false);
            }
            else if (s.State == "editor" && s.Editor != null)
            {
                s.Editor.CancelSession();
            }
            else if (s.State == "long")
            {
                s.CancelConfirmPending = false;
                CloseLongBar(s);
                CloseLongPreview(s);
                if (s.LongWorkerDone || !s.LongStarted) CompleteCancel(s, false);
                // Otherwise the worker observes CancelRequested and finishes through FinishLongCancelled/FinishLongSuccess.
            }
            else CompleteCancel(s, false);
        }

        internal static int EstimateLongTileCount(int width, int height, ImageLimits budget, out bool splittable)
        {
            splittable = true;
            if (width <= 0 || height <= 0 || width > budget.MaxDimension || (long)width > budget.MaxPixels) { splittable = false; return 0; }
            int minHeight = Math.Min(32, height);
            int initial = (int)Math.Min((long)height, Math.Min(budget.MaxPixels / width, (long)budget.MaxDimension));
            if (initial < minHeight) { splittable = false; return 0; }
            if (initial >= height) return 1;
            int overlap = Math.Min(64, Math.Max(1, initial / 4));
            int step = initial - overlap;
            if (step <= 0) { splittable = false; return 0; }
            int lastStart = height - initial;
            int start = 0;
            int count = 0;
            while (true)
            {
                count++;
                if (start >= lastStart) break;
                start = Math.Min(start + step, lastStart);
            }
            return count;
        }

        private string BuildLongOversizeNotice(CaptureSession s, Bitmap baseBitmap, out string tooltip)
        {
            tooltip = null;
            if (s.Mode != CaptureModes.Long) return null;
            int width = baseBitmap.Width, height = baseBitmap.Height;
            bool exceedsDimensions = width > limits.MaxDimension || (long)width * height > limits.MaxPixels;
            if (!exceedsDimensions) return null;
            bool splittable;
            int tiles = EstimateLongTileCount(width, height, limits, out splittable);
            string notice;
            if (!splittable)
                notice = T("长图超出单图上限，确认后可能只能保存完整原图。", "This long image exceeds the single-image limit; the original may only be saved to disk.");
            else if (tiles > limits.MaxImagesPerMessage)
                notice = T("长图预计需要 " + tiles + " 张分片，超过单条消息上限，可能只能保存原图。", "This long image needs about " + tiles + " tiles, above the per-message limit; it may only be saved to disk.");
            else
                notice = T("超长图：确认后保存完整原图，并分约 " + tiles + " 张添加。", "Oversized: on confirm the original is saved and about " + tiles + " tiles are attached.");
            tooltip = notice + "\r\n" + T("完整原图保存目录：", "Full original save folder: ") + oversizedDir;
            return notice;
        }

        private void OpenEditor(CaptureSession s, Bitmap baseBitmap, bool circle, string warning, string warningCode = null)
        {
            s.State = "editor";
            s.Warning = warning;
            s.WarningCode = warningCode;
            string longNotice = null, longNoticeTip = null;
            if (s.Mode == CaptureModes.Long) longNotice = BuildLongOversizeNotice(s, baseBitmap, out longNoticeTip);
            AnnotationEditorForm editor = new AnnotationEditorForm(baseBitmap, circle, s.Mode, warning,
                delegate { RestoreDshWindow(); },
                delegate { if (NativeMethods.IsWindow(s.ForegroundBefore)) ForceForeground(s.ForegroundBefore); },
                longNotice, longNoticeTip);
            s.Editor = editor;
            DialogResult result;
            try { result = editor.ShowDialog(); }
            catch (Exception ex)
            {
                s.Editor = null;
                if (session == s) CompleteFailure(s, "EXPORT_FAILED", ex.Message, true, true);
                return;
            }
            Bitmap final = null;
            if (editor.Confirmed && editor.ResultBitmap != null)
            {
                final = editor.ResultBitmap;
                editor.ResultBitmap = null;
            }
            s.Editor = null;
            try { editor.Dispose(); } catch { }
            if (final != null)
            {
                CompleteDelivery(s, final, circle);
            }
            else
            {
                if (session == s) CompleteCancel(s, true);
            }
        }

        private void LongWorker(CaptureSession s, Bitmap initial, Rectangle region)
        {
            LongCaptureAccumulator acc = null;
            try
            {
                acc = new LongCaptureAccumulator(initial, limits);
                PostAutoPreview(s, acc);
                bool barOverlaps = false, barExcluded = false;
                try
                {
                    ui.Invoke(new Action(delegate
                    {
                        if (s.Bar != null && !s.Bar.IsDisposed)
                        {
                            barOverlaps = s.Bar.Bounds.IntersectsWith(region);
                            barExcluded = s.Bar.ExcludedFromCapture;
                        }
                    }));
                }
                catch { }
                // When the card cannot sit outside the selection, modern Windows can keep it
                // visible but out of the captured pixels. Only fall back to hide/show on systems
                // where that exclusion is unavailable.
                bool hideForCapture = barOverlaps && !barExcluded;
                IntPtr target = s.TargetWindow;
                int cx = region.X + region.Width / 2;
                int cy = region.Y + region.Height / 2;
                int notch = Math.Max(1, Math.Min(4, region.Height / 320));
                int delta = -120 * notch;
                DateTime started = DateTime.UtcNow;
                int noNew = 0;
                const int stableNoNewLimit = 3;
                bool limitWarning = false;
                while (true)
                {
                    if (s.CancelRequested) break;
                    if (s.FinishRequested) break;
                    if (s.PauseRequested) { s.ResumeEvent.Wait(100); continue; }
                    if ((DateTime.UtcNow - started).TotalSeconds >= 120.0) { limitWarning = true; break; }
                    if (hideForCapture)
                    {
                        try { ui.Invoke(new Action(delegate { if (s.Bar != null && !s.Bar.IsDisposed) s.Bar.Hide(); })); } catch { }
                        Thread.Sleep(35);
                    }
                    if (NativeMethods.IsWindow(target))
                    {
                        NativeMethods.SetForegroundWindow(target);
                    }
                    NativeMethods.SetCursorPos(cx, cy);
                    NativeMethods.SendWheelDown(cx, cy, delta);
                    Thread.Sleep(180);
                    if (s.CancelRequested || s.FinishRequested) break;
                    Bitmap frame = null;
                    try { frame = ScreenCapturer.Capture(region); } catch { frame = null; }
                    if (hideForCapture)
                    {
                        PostToUi(delegate
                        {
                            if (s.Bar != null && !s.Bar.IsDisposed) { s.Bar.Show(); s.Bar.TopMost = true; }
                        });
                        Thread.Sleep(30);
                        if (NativeMethods.IsWindow(target)) NativeMethods.SetForegroundWindow(target);
                    }
                    if (frame == null)
                    {
                        noNew++;
                        if (noNew >= stableNoNewLimit) break;
                        Thread.Sleep(180);
                        continue;
                    }
                    int shift = acc.AddFrame(frame);
                    frame.Dispose();
                    if (shift > 0)
                    {
                        noNew = 0;
                        int screens = acc.FramesAdded + 1;
                        int total = acc.TotalHeight;
                        s.LongFramesCaptured = screens;
                        s.LongCapturedHeight = total;
                        string progress = CapturedProgress(screens, total);
                        PostToUi(delegate { if (s.Bar != null && !s.Bar.IsDisposed) s.Bar.UpdateProgress(progress, true); });
                        PostAutoPreview(s, acc);
                    }
                    else
                    {
                        noNew++;
                        if (acc.LimitReached) { limitWarning = true; break; }
                        if (noNew >= stableNoNewLimit) break;
                        // Give lazy-loaded pages and smooth-scroll rendering a longer, progressive
                        // grace period before deciding that the page has really reached the bottom.
                        Thread.Sleep(220 + noNew * 120);
                    }
                    if (acc.LimitReached) { limitWarning = true; break; }
                }
                while (s.CancelConfirmPending && !s.CancelRequested) Thread.Sleep(50);
                if (s.CancelRequested)
                {
                    acc.Dispose(); initial.Dispose();
                    PostToUi(delegate { FinishLongCancelled(s); });
                    return;
                }
                if (acc.FramesAdded == 0)
                {
                    acc.Dispose(); initial.Dispose();
                    PostToUi(delegate { ShowLongProblem(s, "LONG_NO_SCROLL"); });
                    return;
                }
                bool limitEnded = limitWarning || acc.LimitReached;
                bool userFinished = s.FinishRequested;
                LongEndReason reason = limitEnded ? LongEndReason.LimitReached : (userFinished ? LongEndReason.UserFinished : LongEndReason.AutoBottom);
                s.LongFramesCaptured = acc.FramesAdded + 1;
                s.LongCapturedHeight = acc.TotalHeight;
                LongEndReason visibleReason = reason;
                PostToUi(delegate
                {
                    if (session == s && s.Bar != null && !s.Bar.IsDisposed) s.Bar.ShowGenerating(visibleReason, s.LongFramesCaptured, s.LongCapturedHeight);
                });
                Bitmap stitched = null;
                try { stitched = acc.Compose(); }
                catch
                {
                    acc.Dispose(); initial.Dispose();
                    PostToUi(delegate { ShowLongProblem(s, "LONG_STITCH_FAILED"); });
                    return;
                }
                acc.Dispose(); initial.Dispose();
                string warning = limitEnded ? T("已达到单次长截屏上限，已保留当前有效内容。", "Scrolling capture reached its single-capture limit; the valid content so far was kept.") : null;
                string warningCode = String.IsNullOrEmpty(warning) ? null : "LONG_LIMIT_REACHED";
                // Keep the generating state visible long enough to read before the editor opens.
                Thread.Sleep(450);
                Bitmap delivered = stitched;
                PostToUi(delegate { FinishLongSuccess(s, delivered, warning, warningCode); });
            }
            catch
            {
                try { if (acc != null) acc.Dispose(); } catch { }
                try { initial.Dispose(); } catch { }
                if (s.CancelRequested) PostToUi(delegate { FinishLongCancelled(s); });
                else PostToUi(delegate { ShowLongProblem(s, "LONG_STITCH_FAILED"); });
            }
        }

        private void ManualLongWorker(CaptureSession s, Bitmap initial, Rectangle region)
        {
            ManualLongAccumulator acc = null;
            try
            {
                acc = new ManualLongAccumulator(initial, limits);
                PostManualPreview(s, acc);
                DateTime started = DateTime.UtcNow;
                bool timeLimit = false;
                int wheelMap = 0;
                bool lastWasAmbiguous = false;
                while (true)
                {
                    if (s.CancelRequested || s.FinishRequested) break;
                    if (s.PauseRequested || s.CancelConfirmPending) { Thread.Sleep(50); continue; }
                    if ((DateTime.UtcNow - started).TotalMinutes >= 5.0) { timeLimit = true; break; }
                    Bitmap frame = null;
                    try { frame = ScreenCapturer.Capture(region); } catch { frame = null; }
                    if (frame == null) { Thread.Sleep(100); continue; }
                    int wheelSign = 0;
                    WheelInputWatcher watcher = s.WheelWatcher;
                    if (watcher != null) wheelSign = watcher.RecentDeltaSign(900);
                    // Direction is a hard gate once the wheel-sign mapping is calibrated.
                    // Without a recent wheel event (keyboard, scrollbar, touchpad gap) use content matching only.
                    int directionHint = (wheelSign != 0 && wheelMap != 0) ? wheelSign * wheelMap : 0;
                    int direction;
                    int added = acc.AddFrame(frame, directionHint, out direction);
                    frame.Dispose();
                    if (wheelSign != 0 && wheelMap == 0 && direction != 0 && !acc.LastFrameAmbiguous)
                    {
                        // Calibrate once from an unambiguous motion so natural/inverted mouse settings work.
                        wheelMap = direction * wheelSign;
                    }
                    if (acc.LastFrameAmbiguous)
                    {
                        if (!lastWasAmbiguous)
                        {
                            lastWasAmbiguous = true;
                            string ambiguousProgress = ManualProgress(s.LongFramesCaptured, s.LongCapturedHeight);
                            PostToUi(delegate { if (s.Bar != null && !s.Bar.IsDisposed) s.Bar.ShowManual(ambiguousProgress, true); });
                        }
                        Thread.Sleep(95);
                        continue;
                    }
                    if (lastWasAmbiguous)
                    {
                        lastWasAmbiguous = false;
                        string recoveredProgress = ManualProgress(s.LongFramesCaptured, s.LongCapturedHeight);
                        PostToUi(delegate { if (s.Bar != null && !s.Bar.IsDisposed) s.Bar.ShowManual(recoveredProgress); });
                    }
                    if (acc.LastViewportChanged || added > 0)
                    {
                        int screens = Math.Max(1, (int)Math.Ceiling((double)acc.TotalHeight / Math.Max(1, region.Height)));
                        s.LongFramesCaptured = screens;
                        s.LongCapturedHeight = acc.TotalHeight;
                        string progress = ManualProgress(screens, acc.TotalHeight);
                        PostToUi(delegate { if (s.Bar != null && !s.Bar.IsDisposed) s.Bar.UpdateProgress(progress, true); });
                        PostManualPreview(s, acc);
                    }
                    if (acc.LimitReached) break;
                    Thread.Sleep(95);
                }
                while (s.CancelConfirmPending && !s.CancelRequested) Thread.Sleep(50);
                if (s.CancelRequested)
                {
                    acc.Dispose(); initial.Dispose();
                    PostToUi(delegate { FinishLongCancelled(s); });
                    return;
                }
                bool limitEnded = timeLimit || acc.LimitReached;
                s.LongFramesCaptured = Math.Max(1, (int)Math.Ceiling((double)acc.TotalHeight / Math.Max(1, region.Height)));
                s.LongCapturedHeight = acc.TotalHeight;
                LongEndReason reason = limitEnded ? LongEndReason.LimitReached : LongEndReason.UserFinished;
                int screensFinal = s.LongFramesCaptured, heightFinal = s.LongCapturedHeight;
                PostToUi(delegate
                {
                    if (session == s && s.Bar != null && !s.Bar.IsDisposed) s.Bar.ShowGenerating(reason, screensFinal, heightFinal);
                });
                Bitmap stitched = null;
                try { stitched = acc.Compose(); }
                catch
                {
                    acc.Dispose(); initial.Dispose();
                    PostToUi(delegate { ShowLongProblem(s, "LONG_STITCH_FAILED"); });
                    return;
                }
                acc.Dispose(); initial.Dispose();
                string warning = null;
                string warningCode = null;
                if (limitEnded)
                {
                    warning = T("已达到单次长截屏上限，已保留当前有效内容。", "Scrolling capture reached its single-capture limit; the valid content so far was kept.");
                    warningCode = "LONG_LIMIT_REACHED";
                }
                if (acc.HasUnconfirmedSkipped)
                {
                    string skipped = T("有部分滚动内容未能确认是否已出现，已跳过；长图可能不完整，建议重新截取。", "Some scrolled content could not be confirmed as new and was skipped; the long screenshot may be incomplete.");
                    warning = String.IsNullOrEmpty(warning) ? skipped : warning + " " + skipped;
                    warningCode = "LONG_UNCONFIRMED_SKIPPED";
                }
                Thread.Sleep(450);
                Bitmap delivered = stitched;
                PostToUi(delegate { FinishLongSuccess(s, delivered, warning, warningCode); });
            }
            catch
            {
                try { if (acc != null) acc.Dispose(); } catch { }
                try { initial.Dispose(); } catch { }
                if (s.CancelRequested) PostToUi(delegate { FinishLongCancelled(s); });
                else PostToUi(delegate { ShowLongProblem(s, "LONG_STITCH_FAILED"); });
            }
        }

        private void PostToUi(Action action)
        {
            try { if (!ui.IsDisposed) ui.BeginInvoke(action); } catch { }
        }

        private void FinishLongCancelled(CaptureSession s)
        {
            if (session != s) return;
            CompleteCancel(s, true);
        }

        private void ShowLongProblem(CaptureSession s, string code)
        {
            if (session != s) return;
            if (s.CancelRequested) { CompleteCancel(s, true); return; }
            s.LongWorkerDone = true;
            s.PauseRequested = false;
            s.FinishRequested = false;
            s.CancelConfirmPending = false;
            s.ResumeEvent.Set();
            CloseLongPreview(s);
            string title, guidance;
            if (code == "LONG_NO_SCROLL")
            {
                title = T("未检测到页面滚动", "No scrolling detected");
                guidance = T("可能已到底部，或中心点不在可滚动区域。请重新框选可滚动的内容。", "The page may be at the bottom, or its center does not scroll. Select the scrollable area again.");
            }
            else if (code == "LONG_SCROLL_TOO_FAST")
            {
                title = T("滚动过快，未能对齐", "Scrolled too fast to align");
                guidance = T("请重新框选，并缓慢上下滚动鼠标滚轮；已捕获但不完整的内容不会生成。", "Select the area again and scroll the mouse wheel slowly; the incomplete capture will not be generated.");
            }
            else if (code == "LONG_CONTROL_BLOCKED")
            {
                title = T("选区铺满屏幕，无法安全手动补齐", "Full-screen selection cannot be filled manually here");
                guidance = T("请重新框选一个周边留有空间的区域；或者返回改用自动向下滚动。", "Select a slightly smaller area that leaves room around it, or return and use automatic scrolling.");
            }
            else
            {
                title = T("长图生成失败", "Could not build the long screenshot");
                guidance = T("请重新框选后再试；若仍失败，可改用矩形截屏。", "Select the area again and retry; if it still fails, use rectangle capture.");
            }
            if (s.Bar != null && !s.Bar.IsDisposed) s.Bar.ShowError(title, guidance);
        }

        private void FinishLongSuccess(CaptureSession s, Bitmap stitched, string warning, string warningCode = null)
        {
            if (session != s) { stitched.Dispose(); return; }
            if (s.CancelRequested) { stitched.Dispose(); CompleteCancel(s, true); return; }
            s.LongWorkerDone = true;
            CloseLongBar(s);
            CloseLongPreview(s);
            OpenEditor(s, stitched, false, warning, warningCode);
        }

        private void CompleteCancel(CaptureSession s, bool notifyHost)
        {
            if (s == null || s.CleanupDone) return;
            s.CleanupDone = true;
            s.CancelRequested = true;
            s.FinishRequested = true;
            s.CancelConfirmPending = false;
            s.ResumeEvent.Set();
            if (s.Overlay != null) { try { SelectionOverlayForm ov = s.Overlay; s.Overlay = null; ov.CloseSilently(); ov.Dispose(); } catch { } }
            if (s.Editor != null) { try { s.Editor.CancelSession(); } catch { } }
            if (s.Bar != null) { try { LongControlsForm bar = s.Bar; s.Bar = null; bar.CloseSilently(); bar.Dispose(); } catch { } }
            CloseLongPreview(s);
            if (s.Frozen != null) { try { s.Frozen.Dispose(); } catch { } s.Frozen = null; }
            if (s.LongInitial != null) { try { s.LongInitial.Dispose(); } catch { } s.LongInitial = null; }
            if (NativeMethods.IsWindow(s.ForegroundBefore)) { try { ForceForeground(s.ForegroundBefore); } catch { } }
            DeleteCaptureDir(s);
            if (session == s) session = null;
            if (notifyHost)
            {
                Dictionary<string, object> ev = new Dictionary<string, object>();
                ev["type"] = "cancelled"; ev["captureId"] = s.Id;
                WriteEvent(ev);
            }
        }

        private void DeleteCaptureDir(CaptureSession s)
        {
            try
            {
                if (String.IsNullOrEmpty(s.TempDir)) return;
                string root = Path.GetFullPath(tempRoot);
                string dir = Path.GetFullPath(s.TempDir);
                if (dir.StartsWith(root + "\\", StringComparison.OrdinalIgnoreCase) && Directory.Exists(dir)) Directory.Delete(dir, true);
            }
            catch { }
        }

        private void CompleteDelivery(CaptureSession s, Bitmap finalBitmap, bool preserveAlpha)
        {
            string encodeError;
            byte[] png = ImageOperations.EncodePng(finalBitmap, preserveAlpha, out encodeError);
            if (png == null)
            {
                finalBitmap.Dispose();
                CompleteFailure(s, "EXPORT_FAILED", encodeError ?? "PNG encoding failed", true, true);
                return;
            }
            string tempPng = Path.Combine(s.TempDir, "result.png");
            string writeError;
            if (!ImageOperations.WriteFileExclusive(tempPng, png, out writeError))
            {
                finalBitmap.Dispose();
                CompleteFailure(s, "EXPORT_FAILED", "Writing temporary PNG failed: " + writeError, true, true);
                return;
            }
            DeliveryResult res = new DeliveryResult();
            res.CaptureId = s.Id; res.Mode = s.Mode; res.Width = finalBitmap.Width; res.Height = finalBitmap.Height;
            res.Bytes = png.Length; res.Sha256 = Hashing.Sha256Hex(png); res.PngPath = tempPng;
            res.Oversized = s.Mode == CaptureModes.Long && !limits.IsSafeSingle(finalBitmap.Width, finalBitmap.Height, png.Length);
            string clipError;
            bool clipboardOk = ClipboardWriter.TryWrite(finalBitmap, png, preserveAlpha, out clipError);
            res.Clipboard = clipboardOk ? "ok" : "failed";
            res.ClipboardError = clipboardOk ? null : clipError;
            res.Deliverable = true;
            if (res.Oversized)
            {
                string savePath = ImageOperations.UniqueScreenshotPath(oversizedDir, DateTime.Now, out writeError);
                if (savePath == null || !ImageOperations.WriteFileExclusive(savePath, png, out writeError))
                {
                    res.Deliverable = false;
                    res.FailureCode = "SAVE_FAILED";
                    res.FailureMessage = "Saving the complete original failed: " + (writeError ?? "unknown error");
                }
                else
                {
                    res.SavedPath = savePath;
                    List<ArtifactInfo> slices;
                    string sliceCode, sliceMessage;
                    if (!ImageOperations.TryCreateSlices(finalBitmap, s.TempDir, limits, out slices, out sliceCode, out sliceMessage))
                    {
                        res.Deliverable = false;
                        res.FailureCode = sliceCode ?? "UNSPLITABLE_WIDTH";
                        res.FailureMessage = sliceMessage ?? "Unable to create safe tiles";
                    }
                    else res.Slices = slices;
                }
            }
            bool restored = RestoreDshWindow();
            if (!String.IsNullOrEmpty(s.Warning))
            {
                Dictionary<string, object> warning = new Dictionary<string, object>();
                warning["code"] = String.IsNullOrEmpty(s.WarningCode) ? "LONG_LIMIT_REACHED" : s.WarningCode;
                warning["message"] = s.Warning;
                res.Warnings.Add(warning);
            }
            if (!restored)
            {
                Dictionary<string, object> w = new Dictionary<string, object>();
                w["code"] = "FOREGROUND_RESTORE_FAILED";
                w["message"] = "The DSH window could not be brought to the foreground; the image is on the clipboard.";
                res.Warnings.Add(w);
            }
            finalBitmap.Dispose();
            Dictionary<string, object> ev = new Dictionary<string, object>();
            ev["type"] = "completed";
            ev["captureId"] = res.CaptureId; ev["mode"] = res.Mode;
            ev["width"] = res.Width; ev["height"] = res.Height;
            ev["bytes"] = res.Bytes; ev["sha256"] = res.Sha256; ev["pngPath"] = res.PngPath;
            ev["clipboard"] = res.Clipboard;
            if (res.ClipboardError != null) ev["clipboardError"] = res.ClipboardError;
            ev["oversized"] = res.Oversized;
            if (res.SavedPath != null) ev["savedPath"] = res.SavedPath;
            List<Dictionary<string, object>> sliceList = new List<Dictionary<string, object>>();
            for (int i = 0; i < res.Slices.Count; i++)
            {
                Dictionary<string, object> slice = new Dictionary<string, object>();
                ArtifactInfo a = res.Slices[i];
                slice["index"] = i; slice["path"] = a.Path; slice["width"] = a.Width; slice["height"] = a.Height; slice["bytes"] = a.Bytes; slice["sha256"] = a.Sha256;
                sliceList.Add(slice);
            }
            ev["slices"] = sliceList;
            ev["warnings"] = res.Warnings;
            ev["deliverable"] = res.Deliverable;
            if (res.FailureCode != null)
            {
                Dictionary<string, object> failure = new Dictionary<string, object>();
                failure["code"] = res.FailureCode; failure["message"] = res.FailureMessage;
                ev["failure"] = failure;
            }
            WriteEvent(ev);
            s.CleanupDone = true;
            if (session == s) session = null;
            // Keep the capture temp directory for artifact reads until Host ack.
        }

        private void CompleteFailure(CaptureSession s, string code, string message, bool restoreDsh, bool deleteDir)
        {
            if (s == null || s.CleanupDone) return;
            s.CleanupDone = true;
            s.CancelRequested = true;
            s.CancelConfirmPending = false;
            s.ResumeEvent.Set();
            if (s.Overlay != null) { try { SelectionOverlayForm ov = s.Overlay; s.Overlay = null; ov.CloseSilently(); ov.Dispose(); } catch { } }
            if (s.Editor != null) { try { s.Editor.CancelSession(); } catch { } }
            if (s.Bar != null) { try { LongControlsForm bar = s.Bar; s.Bar = null; bar.CloseSilently(); bar.Dispose(); } catch { } }
            CloseLongPreview(s);
            if (s.Frozen != null) { try { s.Frozen.Dispose(); } catch { } s.Frozen = null; }
            if (s.LongInitial != null) { try { s.LongInitial.Dispose(); } catch { } s.LongInitial = null; }
            if (restoreDsh) RestoreDshWindow();
            else if (NativeMethods.IsWindow(s.ForegroundBefore)) { try { ForceForeground(s.ForegroundBefore); } catch { } }
            if (deleteDir) DeleteCaptureDir(s);
            if (session == s) session = null;
            SendError(s.Id, code, message);
            string title = T("截图失败", "Screenshot failed");
            string body = message + "\r\n(" + code + ")";
            try { MessageBox.Show(body, title, MessageBoxButtons.OK, MessageBoxIcon.Error, MessageBoxDefaultButton.Button1, MessageBoxOptions.DefaultDesktopOnly); } catch { }
        }

        private static bool GetWindowTargetSize(IntPtr hwnd, out int width, out int height)
        {
            width = 0; height = 0;
            NativeMethods.WINDOWPLACEMENT placement = new NativeMethods.WINDOWPLACEMENT();
            placement.length = Marshal.SizeOf(typeof(NativeMethods.WINDOWPLACEMENT));
            if (NativeMethods.GetWindowPlacement(hwnd, ref placement))
            {
                NativeMethods.RECT normal = placement.rcNormalPosition;
                width = normal.Right - normal.Left;
                height = normal.Bottom - normal.Top;
                if (width > 0 && height > 0) return true;
            }
            NativeMethods.RECT rect;
            if (!NativeMethods.GetWindowRect(hwnd, out rect)) return false;
            width = rect.Right - rect.Left;
            height = rect.Bottom - rect.Top;
            return width > 0 && height > 0;
        }

        private IntPtr FindDshWindowByPid(uint wantedPid)
        {
            IntPtr best = IntPtr.Zero;
            long bestArea = 0;
            NativeMethods.EnumWindows(delegate(IntPtr hwnd, IntPtr lParam)
            {
                if (!NativeMethods.IsWindowVisible(hwnd)) return true;
                long ex = NativeMethods.GetWindowLongPtr(hwnd, NativeMethods.GWL_EXSTYLE).ToInt64();
                if ((ex & NativeMethods.WS_EX_TOOLWINDOW) != 0) return true;
                int w, h;
                if (!GetWindowTargetSize(hwnd, out w, out h)) return true;
                if (w < 240 || h < 160) return true;
                uint pid;
                NativeMethods.GetWindowThreadProcessId(hwnd, out pid);
                if (pid != wantedPid) return true;
                long area = (long)w * (long)h;
                if (area > bestArea) { bestArea = area; best = hwnd; }
                return true;
            }, IntPtr.Zero);
            return best;
        }

        private IntPtr FindDshWindowByExe()
        {
            if (String.IsNullOrEmpty(dshExe)) return IntPtr.Zero;
            IntPtr best = IntPtr.Zero;
            long bestArea = 0;
            NativeMethods.EnumWindows(delegate(IntPtr hwnd, IntPtr lParam)
            {
                if (!NativeMethods.IsWindowVisible(hwnd)) return true;
                long ex = NativeMethods.GetWindowLongPtr(hwnd, NativeMethods.GWL_EXSTYLE).ToInt64();
                if ((ex & NativeMethods.WS_EX_TOOLWINDOW) != 0) return true;
                int w, h;
                if (!GetWindowTargetSize(hwnd, out w, out h)) return true;
                if (w < 240 || h < 160) return true;
                uint pid;
                NativeMethods.GetWindowThreadProcessId(hwnd, out pid);
                string wantedName = Path.GetFileNameWithoutExtension(dshExe);
                bool matches = false;
                try
                {
                    Process p = Process.GetProcessById((int)pid);
                    string modulePath = null;
                    try { modulePath = p.MainModule.FileName; } catch { }
                    matches = (!String.IsNullOrEmpty(modulePath) && String.Equals(modulePath, dshExe, StringComparison.OrdinalIgnoreCase))
                        || String.Equals(p.ProcessName, wantedName, StringComparison.OrdinalIgnoreCase);
                }
                catch { return true; }
                if (!matches) return true;
                long area = (long)w * (long)h;
                if (area > bestArea) { bestArea = area; best = hwnd; }
                return true;
            }, IntPtr.Zero);
            return best;
        }

        internal static bool ForceForeground(IntPtr window)
        {
            if (window == IntPtr.Zero || !NativeMethods.IsWindow(window)) return false;
            if (NativeMethods.GetForegroundWindow() == window && !NativeMethods.IsIconic(window)) return true;
            if (NativeMethods.IsIconic(window)) NativeMethods.ShowWindow(window, NativeMethods.SW_RESTORE);
            else if (!NativeMethods.IsWindowVisible(window)) NativeMethods.ShowWindow(window, NativeMethods.SW_SHOW);
            uint pid;
            uint foregroundThread = NativeMethods.GetWindowThreadProcessId(NativeMethods.GetForegroundWindow(), out pid);
            uint targetThread = NativeMethods.GetWindowThreadProcessId(window, out pid);
            uint currentThread = NativeMethods.GetCurrentThreadId();
            bool attachedForeground = false;
            bool attachedTarget = false;
            if (foregroundThread != 0 && foregroundThread != currentThread)
            {
                try { attachedForeground = NativeMethods.AttachThreadInput(currentThread, foregroundThread, true); } catch { }
            }
            if (targetThread != 0 && targetThread != currentThread && targetThread != foregroundThread)
            {
                try { attachedTarget = NativeMethods.AttachThreadInput(currentThread, targetThread, true); } catch { }
            }
            int flags = NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_SHOWWINDOW;
            NativeMethods.SetWindowPos(window, new IntPtr(-1), 0, 0, 0, 0, (uint)flags);
            NativeMethods.SetWindowPos(window, new IntPtr(-2), 0, 0, 0, 0, (uint)flags);
            NativeMethods.BringWindowToTop(window);
            NativeMethods.SetForegroundWindow(window);
            try { NativeMethods.SetFocus(window); } catch { }
            if (attachedTarget) { try { NativeMethods.AttachThreadInput(currentThread, targetThread, false); } catch { } }
            if (attachedForeground) { try { NativeMethods.AttachThreadInput(currentThread, foregroundThread, false); } catch { } }
            Thread.Sleep(55);
            return NativeMethods.GetForegroundWindow() == window;
        }

        private bool RestoreDshWindow()
        {
            IntPtr window = FindDshWindowByPid((uint)dshPid);
            if (window == IntPtr.Zero) window = FindDshWindowByExe();
            if (window == IntPtr.Zero) return false;
            return ForceForeground(window);
        }

        private void Shutdown()
        {
            if (shuttingDown) return;
            shuttingDown = true;
            if (session != null)
            {
                CaptureSession s = session;
                session = null;
                s.CancelRequested = true; s.ResumeEvent.Set();
                try { if (s.Overlay != null) { s.Overlay.CloseSilently(); s.Overlay.Dispose(); } } catch { }
                try { if (s.Editor != null) s.Editor.CancelSession(); } catch { }
                try { if (s.Bar != null) { s.Bar.CloseSilently(); s.Bar.Dispose(); } } catch { }
                try { if (s.Frozen != null) s.Frozen.Dispose(); } catch { }
                DeleteCaptureDir(s);
            }
            if (hotkeyRegistered && activeHotkeyId != 0 && ui.IsHandleCreated)
            {
                try { NativeMethods.UnregisterHotKey(ui.Handle, activeHotkeyId); } catch { }
                hotkeyRegistered = false;
            }
            try { parentTimer.Dispose(); } catch { }
            try { lock (outputLock) { output.Flush(); } } catch { }
            try { Application.ExitThread(); } catch { }
            ThreadPool.QueueUserWorkItem(delegate { Thread.Sleep(120); try { Environment.Exit(0); } catch { } });
        }
    }
}
