using System;
using System.Runtime.InteropServices;

namespace TaskbarSpeedo
{
    /// <summary>
    /// Thin P/Invoke layer. Kept in one place so the rest of the app stays managed.
    /// </summary>
    internal static class Native
    {
        // --- Icon handle lifetime (avoid GDI leaks when swapping tray icons every tick) ---
        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool DestroyIcon(IntPtr hIcon);

        // --- Working set trimming (keep idle RAM low) ---
        [DllImport("kernel32.dll")]
        private static extern IntPtr GetCurrentProcess();

        [DllImport("kernel32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetProcessWorkingSetSize(IntPtr proc, IntPtr min, IntPtr max);

        /// <summary>Ask Windows to trim the working set. -1/-1 = trim to minimum; pages fault back in as needed.</summary>
        public static void TrimWorkingSet()
        {
            try { SetProcessWorkingSetSize(GetCurrentProcess(), new IntPtr(-1), new IntPtr(-1)); }
            catch { /* best effort */ }
        }

        // ----------------------------------------------------------------- DPI

        // Message the shell sends a top-level window when its monitor's DPI changes.
        public const int WM_DPICHANGED = 0x02E0;

        [DllImport("user32.dll")]
        private static extern bool SetProcessDpiAwarenessContext(IntPtr value);
        // DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2 == (HANDLE)-4
        private static readonly IntPtr Per_Monitor_Aware_V2 = new IntPtr(-4);

        [DllImport("shcore.dll")]
        private static extern int SetProcessDpiAwareness(int value); // 2 = per-monitor

        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        [DllImport("user32.dll")]
        private static extern uint GetDpiForWindow(IntPtr hwnd);

        [DllImport("user32.dll")]
        private static extern uint GetDpiForSystem();

        [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Auto)]
        private static extern IntPtr FindWindow(string className, string windowName);

        /// <summary>
        /// Make the process Per-Monitor-V2 DPI aware in code (no manifest / no .exe.config needed),
        /// so it renders correctly at any scale and reacts to live DPI changes. Falls back
        /// gracefully on older Windows. Must be called before any window is created.
        /// </summary>
        public static void EnableDpiAwareness()
        {
            try { if (SetProcessDpiAwarenessContext(Per_Monitor_Aware_V2)) return; } catch { }
            try { if (SetProcessDpiAwareness(2) == 0) return; } catch { }      // S_OK
            try { SetProcessDPIAware(); } catch { }                            // system-aware fallback
        }

        /// <summary>Effective DPI for a window (per-monitor), 96 fallback.</summary>
        public static int DpiForWindow(IntPtr hwnd)
        {
            try
            {
                uint d = GetDpiForWindow(hwnd);
                if (d >= 48) return (int)d;
            }
            catch { }
            return SystemDpi();
        }

        public static int SystemDpi()
        {
            try { uint d = GetDpiForSystem(); if (d >= 48) return (int)d; } catch { }
            return 96;
        }

        private static IntPtr _tray = IntPtr.Zero;

        /// <summary>DPI of the taskbar/notification area, so tray icons render at the right size.</summary>
        public static int TaskbarDpi()
        {
            try
            {
                if (_tray == IntPtr.Zero) _tray = FindWindow("Shell_TrayWnd", null);
                if (_tray != IntPtr.Zero) return DpiForWindow(_tray);
            }
            catch { }
            return SystemDpi();
        }

        /// <summary>Scale a 96-dpi value to the given DPI.</summary>
        public static int Scale(int value96, int dpi) => (int)Math.Round(value96 * dpi / 96.0);
    }
}
