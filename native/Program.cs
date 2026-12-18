using System;
using System.Windows.Forms;

namespace DshScreenshot
{
    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            NativeMethods.EnableDpiAwareness();
            bool selfTest = false;
            bool clipboardSelfTest = false;
            bool layoutSelfTest = false;
            bool focusSelfTest = false;
            for (int i = 0; i < args.Length; i++) if (args[i] == "--selftest") selfTest = true;
            for (int i = 0; i < args.Length; i++) if (args[i] == "--clipboard-selftest") clipboardSelfTest = true;
            for (int i = 0; i < args.Length; i++) if (args[i] == "--layout-selftest") layoutSelfTest = true;
            for (int i = 0; i < args.Length; i++) if (args[i] == "--focus-selftest") focusSelfTest = true;
            if (layoutSelfTest) return SelfTest.RunLayoutCheck();
            if (focusSelfTest) return SelfTest.RunFocusCheck();
            if (clipboardSelfTest) return SelfTest.RunClipboardCheck();
            if (selfTest)
            {
                return SelfTest.Run();
            }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            try
            {
                HelperApp app = new HelperApp(args);
                app.Run();
                return 0;
            }
            catch (Exception ex)
            {
                try
                {
                    System.IO.StreamWriter writer = new System.IO.StreamWriter(Console.OpenStandardError(), new System.Text.UTF8Encoding(false));
                    writer.WriteLine("fatal: " + ex.ToString());
                    writer.Flush();
                }
                catch { }
                return 1;
            }
        }
    }
}
