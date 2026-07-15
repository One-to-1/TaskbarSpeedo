using System;
using System.Windows.Forms;
using Microsoft.Win32;

namespace TaskbarSpeedo
{
    /// <summary>
    /// Start-with-Windows via the per-user Run key. No admin rights, no writes outside HKCU,
    /// and it always points at wherever the (portable) exe currently lives.
    /// </summary>
    internal static class Autostart
    {
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string ValueName = "TaskbarSpeedo";

        public static bool IsEnabled()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(RunKey, false))
                    return k?.GetValue(ValueName) != null;
            }
            catch { return false; }
        }

        public static void Set(bool enabled)
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(RunKey, true) ??
                               Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (k == null) return;
                    if (enabled)
                        k.SetValue(ValueName, "\"" + Application.ExecutablePath + "\"");
                    else if (k.GetValue(ValueName) != null)
                        k.DeleteValue(ValueName, false);
                }
            }
            catch { /* best effort */ }
        }
    }
}
