using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net.NetworkInformation;

namespace TaskbarSpeedo
{
    /// <summary>
    /// Samples adapter byte counters and derives download/upload bytes-per-second.
    /// Driven externally (call <see cref="Sample"/> from a timer) so there is exactly one
    /// timer in the whole app — nothing spins on its own.
    /// </summary>
    public sealed class NetworkMonitor
    {
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private long _lastTicks;
        private long _lastRx;
        private long _lastTx;
        private bool _primed;

        /// <summary>Adapter name to watch, or "Auto" to aggregate all operational adapters.</summary>
        public string Adapter { get; set; } = "Auto";

        public double DownBps { get; private set; }
        public double UpBps { get; private set; }

        /// <summary>Total bytes since the app started (for the tooltip/session counters).</summary>
        public long SessionRx { get; private set; }
        public long SessionTx { get; private set; }

        /// <summary>Reset baselines so the next sample re-primes (used after changing adapter).</summary>
        public void Reset()
        {
            _primed = false;
            DownBps = 0;
            UpBps = 0;
        }

        public void Sample()
        {
            ReadCounters(out long rx, out long tx);
            long now = _clock.ElapsedMilliseconds;

            if (!_primed)
            {
                _lastRx = rx; _lastTx = tx; _lastTicks = now;
                _primed = true;
                return;
            }

            double seconds = (now - _lastTicks) / 1000.0;
            if (seconds <= 0) return;

            // Counters are cumulative and can reset (adapter reconnect, 32-bit wrap on old NICs).
            long dRx = rx - _lastRx;
            long dTx = tx - _lastTx;
            if (dRx < 0) dRx = 0;
            if (dTx < 0) dTx = 0;

            DownBps = dRx / seconds;
            UpBps = dTx / seconds;
            SessionRx += dRx;
            SessionTx += dTx;

            _lastRx = rx; _lastTx = tx; _lastTicks = now;
        }

        private void ReadCounters(out long rx, out long tx)
        {
            rx = 0; tx = 0;
            NetworkInterface[] nics;
            try { nics = NetworkInterface.GetAllNetworkInterfaces(); }
            catch { return; }

            bool all = string.IsNullOrEmpty(Adapter) ||
                       Adapter.Equals("Auto", StringComparison.OrdinalIgnoreCase);

            foreach (var ni in nics)
            {
                if (ni.OperationalStatus != OperationalStatus.Up) continue;
                if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                if (ni.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;
                if (!all && !ni.Name.Equals(Adapter, StringComparison.OrdinalIgnoreCase)) continue;

                try
                {
                    var s = ni.GetIPv4Statistics();
                    rx += s.BytesReceived;
                    tx += s.BytesSent;
                }
                catch { /* some virtual adapters throw; skip */ }
            }
        }

        /// <summary>Names of adapters currently operational, for the settings dropdown.</summary>
        public static List<string> ListAdapters()
        {
            var list = new List<string> { "Auto" };
            try
            {
                foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                    if (ni.OperationalStatus == OperationalStatus.Up)
                        list.Add(ni.Name);
                }
            }
            catch { /* ignore */ }
            return list;
        }
    }
}
