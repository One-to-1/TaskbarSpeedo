using System;
using System.Globalization;

namespace TaskbarSpeedo
{
    public enum SpeedUnit
    {
        Auto,   // adaptive: B/s, KB/s, MB/s, GB/s
        KBps,   // kilobytes / second
        MBps,   // megabytes / second
        Kbps,   // kilobits / second
        Mbps    // megabits / second
    }

    /// <summary>Formats a bytes-per-second value into a compact string for tray/bar display.</summary>
    public static class SpeedFormatter
    {
        private static readonly string[] ByteScale = { "B", "K", "M", "G" };

        /// <summary>Short form for the cramped tray icon, e.g. "1.2M" or "930K". Max ~4 chars.</summary>
        public static string Short(double bytesPerSec, SpeedUnit unit)
        {
            return Format(bytesPerSec, unit, compact: true);
        }

        /// <summary>Full form for the floating bar / tooltip, e.g. "1.24 MB/s".</summary>
        public static string Full(double bytesPerSec, SpeedUnit unit)
        {
            return Format(bytesPerSec, unit, compact: false);
        }

        private static string Format(double bps, SpeedUnit unit, bool compact)
        {
            if (bps < 0) bps = 0;
            var ci = CultureInfo.InvariantCulture;

            switch (unit)
            {
                case SpeedUnit.KBps:
                    return compact ? Num(bps / 1024.0, ci) + "K"
                                   : (bps / 1024.0).ToString("0.0", ci) + " KB/s";
                case SpeedUnit.MBps:
                    return compact ? Num(bps / 1048576.0, ci) + "M"
                                   : (bps / 1048576.0).ToString("0.00", ci) + " MB/s";
                case SpeedUnit.Kbps:
                    return compact ? Num(bps * 8.0 / 1000.0, ci) + "k"
                                   : (bps * 8.0 / 1000.0).ToString("0.0", ci) + " Kbps";
                case SpeedUnit.Mbps:
                    return compact ? Num(bps * 8.0 / 1000000.0, ci) + "m"
                                   : (bps * 8.0 / 1000000.0).ToString("0.00", ci) + " Mbps";
                default:
                    return AutoBytes(bps, ci, compact);
            }
        }

        private static string AutoBytes(double bps, CultureInfo ci, bool compact)
        {
            int scale = 0;
            double v = bps;
            while (v >= 1024.0 && scale < ByteScale.Length - 1) { v /= 1024.0; scale++; }
            string suffix = ByteScale[scale];
            if (compact)
                return Num(v, ci) + (scale == 0 ? "B" : suffix);
            return v.ToString(scale == 0 ? "0" : "0.00", ci) + " " + suffix + (scale == 0 ? "/s" : "B/s");
        }

        /// <summary>Compact number: keep it to ~3 significant chars so it fits the tray icon.</summary>
        private static string Num(double v, CultureInfo ci)
        {
            if (v >= 100) return v.ToString("0", ci);       // 100, 999
            if (v >= 10) return v.ToString("0", ci);        // 12, 99  (drop decimal to save width)
            return v.ToString("0.0", ci);                   // 1.2, 9.9
        }
    }
}
