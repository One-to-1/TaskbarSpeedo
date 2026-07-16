using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;
using Microsoft.Win32;

namespace TaskbarSpeedo
{
    public enum TrayMode
    {
        Off,        // no tray icon
        Glyph,      // one static up/down arrows icon; live speed shown on hover (most legible)
        Combined,   // one icon: download on top line, upload on bottom line
        Dual        // two icons: one download, one upload
    }

    /// <summary>
    /// All user-tunable options. Persisted as a plain, human-editable key=value file so a
    /// portable copy stays self-describing and hand-editable. No registry, no JSON dependency.
    /// </summary>
    public sealed class AppSettings
    {
        // --- Monitoring ---
        public string Adapter = "Auto";        // "Auto" = aggregate all up-and-running adapters, else NIC name
        public int IntervalMs = 1000;          // sample period
        public SpeedUnit Unit = SpeedUnit.Auto;

        // When true (default), tray/bar colors follow the current Windows light/dark taskbar
        // theme — neutral, native-looking, no custom colors. Set false once the user picks a color.
        public bool AutoTheme = true;

        // Power: when false (default), sampling only runs while a tray icon or the floating bar
        // is hovered — the timer is stopped otherwise, so an idle tray costs ~nothing. When true,
        // sampling runs continuously. Showing the floating bar forces continuous sampling too,
        // since the bar is an always-visible readout.
        public bool AlwaysActive = false;

        // --- Tray ---
        public TrayMode TrayMode = TrayMode.Glyph;
        public string TrayFont = "Segoe UI";
        public Color TrayDownColor = Color.White;      // overwritten by ApplyTheme when AutoTheme
        public Color TrayUpColor = Color.White;
        public Color TrayBackColor = Color.Transparent;

        // --- Floating bar ---
        public bool ShowFloatingBar = false;
        public int FloatX = -1;                // -1 => auto place near tray on first show
        public int FloatY = -1;
        public string BarFont = "Segoe UI";
        public float BarFontSize = 9f;         // matches the taskbar clock / battery-% text
        public Color BarDownColor = Color.White;
        public Color BarUpColor = Color.White;
        public Color BarBackColor = Color.FromArgb(32, 32, 32);
        public int BarOpacity = 90;            // percent
        public bool BarClickThrough = false;   // let clicks pass to windows underneath
        public bool BarLocked = false;         // disable dragging

        // Speed graph, drawn in the floating bar. Off by default (costs nothing when off).
        public bool ShowGraph = false;
        public int GraphSeconds = 10;          // width of the history window shown in the graph

        // --- General ---
        public bool StartWithWindows = false;

        // ---------------------------------------------------------------------

        private string _path; // resolved file we loaded from / will save to

        public static AppSettings Load()
        {
            var s = new AppSettings();
            s._path = ResolvePath(preferExeDir: true, forWrite: false);
            if (s._path != null && File.Exists(s._path))
            {
                try { s.Apply(File.ReadAllLines(s._path)); }
                catch { /* corrupt file => keep defaults */ }
            }
            s.ApplyTheme();
            return s;
        }

        /// <summary>
        /// When <see cref="AutoTheme"/> is on, derive neutral colors from the current Windows
        /// light/dark taskbar theme so the widget looks native. No-op once the user picks a color.
        /// </summary>
        public void ApplyTheme()
        {
            if (!AutoTheme) return;
            bool light = IsLightTaskbar();
            Color text = light ? Color.FromArgb(23, 23, 23) : Color.White;
            TrayDownColor = text;
            TrayUpColor = text;
            TrayBackColor = Color.Transparent;
            BarDownColor = text;
            BarUpColor = text;
            BarBackColor = light ? Color.FromArgb(243, 243, 243) : Color.FromArgb(32, 32, 32);
        }

        /// <summary>Reads the OS setting that controls the taskbar's light/dark appearance.</summary>
        private static bool IsLightTaskbar()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(
                    @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", false))
                {
                    var v = k?.GetValue("SystemUsesLightTheme");
                    if (v is int i) return i != 0;
                }
            }
            catch { }
            return false; // default: dark taskbar
        }

        public void Save()
        {
            // Prefer next-to-exe (portable); fall back to AppData if that folder is read-only.
            var target = _path ?? ResolvePath(preferExeDir: true, forWrite: true);
            try
            {
                File.WriteAllText(target, Serialize(), Encoding.UTF8);
                _path = target;
            }
            catch
            {
                var fallback = AppDataPath();
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(fallback));
                    File.WriteAllText(fallback, Serialize(), Encoding.UTF8);
                    _path = fallback;
                }
                catch { /* give up silently; settings just won't persist */ }
            }
        }

        // --- path resolution: exe dir first (portable), then AppData ---
        private static string ExeDirPath()
        {
            var dir = AppDomain.CurrentDomain.BaseDirectory;
            return Path.Combine(dir, "TaskbarSpeedo.ini");
        }

        private static string AppDataPath()
        {
            var dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "TaskbarSpeedo");
            return Path.Combine(dir, "TaskbarSpeedo.ini");
        }

        private static string ResolvePath(bool preferExeDir, bool forWrite)
        {
            var exe = ExeDirPath();
            var app = AppDataPath();
            if (!forWrite)
            {
                // On load, an existing AppData file wins only if the exe-dir one is absent.
                if (File.Exists(exe)) return exe;
                if (File.Exists(app)) return app;
                return exe; // default target
            }
            return exe;
        }

        // ---------------------------------------------------------------------

        private string Serialize()
        {
            var sb = new StringBuilder();
            sb.AppendLine("# TaskbarSpeedo settings. Edit while the app is closed, or use the Settings dialog.");
            sb.AppendLine("Adapter=" + Adapter);
            sb.AppendLine("IntervalMs=" + IntervalMs.ToString(CultureInfo.InvariantCulture));
            sb.AppendLine("Unit=" + Unit);
            sb.AppendLine("AutoTheme=" + AutoTheme);
            sb.AppendLine("AlwaysActive=" + AlwaysActive);
            sb.AppendLine("TrayMode=" + TrayMode);
            sb.AppendLine("TrayFont=" + TrayFont);
            sb.AppendLine("TrayDownColor=" + Hex(TrayDownColor));
            sb.AppendLine("TrayUpColor=" + Hex(TrayUpColor));
            sb.AppendLine("TrayBackColor=" + Hex(TrayBackColor));
            sb.AppendLine("ShowFloatingBar=" + ShowFloatingBar);
            sb.AppendLine("FloatX=" + FloatX.ToString(CultureInfo.InvariantCulture));
            sb.AppendLine("FloatY=" + FloatY.ToString(CultureInfo.InvariantCulture));
            sb.AppendLine("BarFont=" + BarFont);
            sb.AppendLine("BarFontSize=" + BarFontSize.ToString(CultureInfo.InvariantCulture));
            sb.AppendLine("BarDownColor=" + Hex(BarDownColor));
            sb.AppendLine("BarUpColor=" + Hex(BarUpColor));
            sb.AppendLine("BarBackColor=" + Hex(BarBackColor));
            sb.AppendLine("BarOpacity=" + BarOpacity.ToString(CultureInfo.InvariantCulture));
            sb.AppendLine("BarClickThrough=" + BarClickThrough);
            sb.AppendLine("BarLocked=" + BarLocked);
            sb.AppendLine("ShowGraph=" + ShowGraph);
            sb.AppendLine("GraphSeconds=" + GraphSeconds.ToString(CultureInfo.InvariantCulture));
            sb.AppendLine("StartWithWindows=" + StartWithWindows);
            return sb.ToString();
        }

        private void Apply(IEnumerable<string> lines)
        {
            foreach (var raw in lines)
            {
                var line = raw.Trim();
                if (line.Length == 0 || line[0] == '#') continue;
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                var key = line.Substring(0, eq).Trim();
                var val = line.Substring(eq + 1).Trim();
                try { Set(key, val); } catch { /* ignore bad line */ }
            }
        }

        private void Set(string key, string val)
        {
            switch (key)
            {
                case "Adapter": Adapter = val; break;
                case "IntervalMs": IntervalMs = ClampInterval(ParseInt(val, 1000)); break;
                case "Unit": Unit = ParseEnum(val, SpeedUnit.Auto); break;
                case "AutoTheme": AutoTheme = ParseBool(val); break;
                case "AlwaysActive": AlwaysActive = ParseBool(val); break;
                case "TrayMode": TrayMode = ParseEnum(val, TrayMode.Combined); break;
                case "TrayFont": TrayFont = val; break;
                case "TrayDownColor": TrayDownColor = ParseColor(val, TrayDownColor); break;
                case "TrayUpColor": TrayUpColor = ParseColor(val, TrayUpColor); break;
                case "TrayBackColor": TrayBackColor = ParseColor(val, TrayBackColor); break;
                case "ShowFloatingBar": ShowFloatingBar = ParseBool(val); break;
                case "FloatX": FloatX = ParseInt(val, -1); break;
                case "FloatY": FloatY = ParseInt(val, -1); break;
                case "BarFont": BarFont = val; break;
                case "BarFontSize": BarFontSize = ParseFloat(val, 9f); break;
                case "BarDownColor": BarDownColor = ParseColor(val, BarDownColor); break;
                case "BarUpColor": BarUpColor = ParseColor(val, BarUpColor); break;
                case "BarBackColor": BarBackColor = ParseColor(val, BarBackColor); break;
                case "BarOpacity": BarOpacity = Clamp(ParseInt(val, 85), 10, 100); break;
                case "BarClickThrough": BarClickThrough = ParseBool(val); break;
                case "BarLocked": BarLocked = ParseBool(val); break;
                case "ShowGraph": ShowGraph = ParseBool(val); break;
                case "GraphSeconds": GraphSeconds = ClampGraphSeconds(ParseInt(val, 10)); break;
                case "StartWithWindows": StartWithWindows = ParseBool(val); break;
            }
        }

        public static int ClampInterval(int ms) => Clamp(ms, 250, 10000);
        public static int ClampGraphSeconds(int s) => Clamp(s, 3, 120);
        private static int Clamp(int v, int lo, int hi) => v < lo ? lo : (v > hi ? hi : v);

        private static int ParseInt(string s, int def) =>
            int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : def;
        private static float ParseFloat(string s, float def) =>
            float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : def;
        private static bool ParseBool(string s) =>
            s.Equals("true", StringComparison.OrdinalIgnoreCase) || s == "1";

        private static T ParseEnum<T>(string s, T def) where T : struct =>
            Enum.TryParse(s, true, out T v) ? v : def;

        private static string Hex(Color c) =>
            "#" + c.A.ToString("X2") + c.R.ToString("X2") + c.G.ToString("X2") + c.B.ToString("X2");

        private static Color ParseColor(string s, Color def)
        {
            s = s.Trim();
            if (s.StartsWith("#")) s = s.Substring(1);
            if (s.Length == 8 &&
                uint.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var argb))
                return Color.FromArgb((int)argb);
            if (s.Length == 6 &&
                uint.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var rgb))
                return Color.FromArgb((int)(0xFF000000 | rgb));
            return def;
        }
    }
}
