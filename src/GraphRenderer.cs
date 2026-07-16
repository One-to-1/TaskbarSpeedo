using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace TaskbarSpeedo
{
    /// <summary>
    /// Draws the download/upload sparkline shared by the floating bar and the tray hover popup:
    /// download as a filled area, upload as a line, auto-scaled to the window's peak.
    /// The caller passes reusable buffers so painting allocates nothing steady-state.
    /// </summary>
    internal static class GraphRenderer
    {
        public static void Draw(Graphics g, Rectangle r, SpeedHistory history,
                                Color downColor, Color upColor, int dpi,
                                ref double[] downBuf, ref double[] upBuf)
        {
            if (history == null || r.Width < 4 || r.Height < 4) return;

            using (var axis = new Pen(Color.FromArgb(45, downColor)))
                g.DrawLine(axis, r.Left, r.Bottom, r.Right, r.Bottom);

            int cap = history.Capacity;
            if (downBuf == null || downBuf.Length < cap) { downBuf = new double[cap]; upBuf = new double[cap]; }
            int n = history.Snapshot(downBuf, upBuf);
            if (n < 2) return;

            double max = 1;
            for (int i = 0; i < n; i++)
            {
                if (downBuf[i] > max) max = downBuf[i];
                if (upBuf[i] > max) max = upBuf[i];
            }

            var prev = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float pw = Math.Max(1f, Native.Scale(1, dpi));

            var dpts = new PointF[n];
            var upts = new PointF[n];
            for (int i = 0; i < n; i++)
            {
                float x = r.Left + (r.Width - 1f) * i / (n - 1);
                dpts[i] = new PointF(x, Y(r, downBuf[i], max));
                upts[i] = new PointF(x, Y(r, upBuf[i], max));
            }

            var poly = new PointF[n + 2];
            poly[0] = new PointF(dpts[0].X, r.Bottom);
            for (int i = 0; i < n; i++) poly[i + 1] = dpts[i];
            poly[n + 1] = new PointF(dpts[n - 1].X, r.Bottom);
            using (var fill = new SolidBrush(Color.FromArgb(70, downColor)))
                g.FillPolygon(fill, poly);
            using (var line = new Pen(downColor, pw))
                g.DrawLines(line, dpts);
            using (var line = new Pen(upColor, pw))
                g.DrawLines(line, upts);

            g.SmoothingMode = prev;
        }

        private static float Y(Rectangle r, double v, double max) =>
            r.Bottom - (float)(v / max) * (r.Height - 1);
    }
}
