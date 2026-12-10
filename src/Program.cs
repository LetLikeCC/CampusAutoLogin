using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace CampusAutoLogin
{
    internal static class Program
    {
#if DEBUG_DIAG
        private const string MutexName = "Global\\CampusAutoLogin_Debug_SingleInstance_v1";
        public static readonly int ShowMainWindowMessage = RegisterWindowMessage("CampusAutoLogin_Debug_ShowMainWindow_v1");
#else
        private const string MutexName = "Global\\CampusAutoLogin_SingleInstance_v1";
        public static readonly int ShowMainWindowMessage = RegisterWindowMessage("CampusAutoLogin_ShowMainWindow_v1");
#endif
        private static readonly IntPtr HwndBroadcast = new IntPtr(0xffff);

        [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Auto)]
        private static extern int RegisterWindowMessage(string lpString);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool PostMessage(IntPtr hwnd, int msg, IntPtr wparam, IntPtr lparam);

        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        [STAThread]
        private static void Main(string[] args)
        {
            bool createdNew;
            using (Mutex mutex = new Mutex(true, MutexName, out createdNew))
            {
                if (!createdNew)
                {
                    PostMessage(HwndBroadcast, ShowMainWindowMessage, IntPtr.Zero, IntPtr.Zero);
                    return;
                }

                try { SetProcessDPIAware(); } catch { }

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);

                bool startSilent = false;
                if (args != null)
                {
                    for (int i = 0; i < args.Length; i++)
                    {
                        if (string.Equals(args[i], "--silent", StringComparison.OrdinalIgnoreCase))
                        {
                            startSilent = true;
                            break;
                        }
                    }
                }

                Application.Run(new MainForm(startSilent));
            }
        }
    }
}
