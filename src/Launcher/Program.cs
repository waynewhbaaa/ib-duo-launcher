using System;
using System.Windows.Forms;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
#if PREVIEW
        Application.SetHighDpiMode(HighDpiMode.SystemAware);
#endif
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
#if PREVIEW
        if (args.Length == 1 && args[0]=="--check") return Desktop.CheckPreview();
        if (args.Length != 0) return 2;
        using (var demo = new DemoBackend())
        using (var window = new Desktop(demo)) Application.Run(window);
#else
        if (args.Length != 0) return 2;
#if PEER
        const string role = "P1";
#else
        const string role = "Host";
#endif
        using (var mutex = new System.Threading.Mutex(false, @"Local\IB-Duo-RemoteRandom-" + role))
        {
            bool owned;
            try { owned = mutex.WaitOne(0); }
            catch (System.Threading.AbandonedMutexException) { owned = true; }
            if (!owned)
            {
                MessageBox.Show("启动器已经打开，请切回原来的窗口。", "IB Duo", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return 1;
            }
            try
            {
                using (var runtime = new LocalBackend())
                using (var window = new Desktop(runtime)) Application.Run(window);
            }
            finally { mutex.ReleaseMutex(); }
        }
#endif
        return 0;
    }
}
