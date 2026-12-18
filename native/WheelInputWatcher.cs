using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace DshScreenshot
{
    /// <summary>
    /// Observes (never swallows) mouse-wheel messages while manual capture is active. The sign is
    /// translated to a viewport direction only after calibrating against actual content motion,
    /// so system "natural/inverted scrolling" does not invert the user's intent.
    /// </summary>
    public sealed class WheelInputWatcher : IDisposable
    {
        private NativeMethods.LowLevelMouseProc proc;
        private IntPtr hook = IntPtr.Zero;
        private int lastSign;
        private long lastTicks;

        public bool Installed { get { return hook != IntPtr.Zero; } }

        public WheelInputWatcher()
        {
            proc = HookProc;
        }

        public bool Install()
        {
            if (hook != IntPtr.Zero) return true;
            try { hook = NativeMethods.SetWindowsHookExMouse(NativeMethods.WH_MOUSE_LL, proc, NativeMethods.GetModuleHandle(null), 0); }
            catch { hook = IntPtr.Zero; }
            return hook != IntPtr.Zero;
        }

        /// <summary>Sign of the most recent wheel delta within maxAgeMs, or 0 when stale/none.</summary>
        public int RecentDeltaSign(int maxAgeMs)
        {
            long ticks = Interlocked.Read(ref lastTicks);
            if (ticks == 0) return 0;
            if (DateTime.UtcNow.Ticks - ticks > TimeSpan.FromMilliseconds(maxAgeMs).Ticks) return 0;
            return lastSign;
        }

        public long LastEventTicks { get { return Interlocked.Read(ref lastTicks); } }

        public void Reset()
        {
            Interlocked.Exchange(ref lastSign, 0);
            Interlocked.Exchange(ref lastTicks, 0);
        }

        private IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam)
        {
            try
            {
                if (nCode >= 0 && wParam.ToInt32() == NativeMethods.WM_MOUSEWHEEL)
                {
                    NativeMethods.MSLLHOOKSTRUCT info = (NativeMethods.MSLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(NativeMethods.MSLLHOOKSTRUCT));
                    short delta = unchecked((short)((info.mouseData >> 16) & 0xFFFF));
                    if (delta != 0)
                    {
                        Interlocked.Exchange(ref lastSign, delta > 0 ? 1 : -1);
                        Interlocked.Exchange(ref lastTicks, DateTime.UtcNow.Ticks);
                    }
                }
            }
            catch { }
            return NativeMethods.CallNextHookEx(hook, nCode, wParam, lParam);
        }

        public void Dispose()
        {
            if (hook != IntPtr.Zero)
            {
                try { NativeMethods.UnhookWindowsHookEx(hook); } catch { }
                hook = IntPtr.Zero;
            }
            proc = null;
        }
    }
}
