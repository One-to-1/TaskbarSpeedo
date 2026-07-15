using System;
using System.Threading;
using System.Windows.Forms;

namespace TaskbarSpeedo
{
    internal static class Program
    {
        private static Mutex _single;

        [STAThread]
        private static void Main()
        {
            // One instance only — a second launch just exits quietly.
            bool created;
            _single = new Mutex(true, "TaskbarSpeedo.SingleInstance.9E2F", out created);
            if (!created) return;

            // Per-Monitor-V2 DPI awareness — must precede any window/UI creation.
            Native.EnableDpiAwareness();

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            try
            {
                Application.Run(new TrayAppContext());
            }
            finally
            {
                _single.ReleaseMutex();
                _single.Dispose();
            }
        }
    }
}
