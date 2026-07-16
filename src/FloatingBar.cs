using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace TaskbarSpeedo
{
    /// <summary>
    /// A frameless, always-on-top readout that sits over the taskbar. Draggable (unless locked),
    /// optionally click-through, position persisted. Never takes focus or appears in Alt-Tab.
    /// Fully DPI-aware: fonts and padding scale to the monitor it's on, and it follows the
    /// cursor across monitors of different scale via WM_DPICHANGED.
    /// </summary>
    public sealed class FloatingBar : Form
    {
        private readonly AppSettings _s;
        private readonly Action _persist;   // called (debounced by caller) after a move
        private readonly SpeedHistory _history;
        private readonly Action _onHoverStart, _onHoverEnd;
        private string _down = "0";
        private string _up = "0";
        private bool _dragging;
        private Point _dragOffset;
        private int _dpi = 96;
        private double[] _gd, _gu;   // reusable graph snapshot buffers

        public FloatingBar(AppSettings s, Action persist, ContextMenuStrip menu,
                           SpeedHistory history, Action onHoverStart, Action onHoverEnd)
        {
            _s = s;
            _persist = persist;
            _history = history;
            _onHoverStart = onHoverStart;
            _onHoverEnd = onHoverEnd;
            ContextMenuStrip = menu;

            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            DoubleBuffered = true;
            BackColor = _s.BarBackColor;
            Opacity = Clamp(_s.BarOpacity, 10, 100) / 100.0;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);

            Size = new Size(120, 26);
            PlaceInitial();
        }

        // Keep the bar out of Alt-Tab, un-activatable, and layered/transparent when click-through.
        protected override CreateParams CreateParams
        {
            get
            {
                const int WS_EX_TOOLWINDOW = 0x00000080;
                const int WS_EX_NOACTIVATE = 0x08000000;
                const int WS_EX_LAYERED = 0x00080000;
                const int WS_EX_TRANSPARENT = 0x00000020;
                var cp = base.CreateParams;
                cp.ExStyle |= WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE;
                // _s is null while the base Form ctor first probes CreateParams; the real
                // window handle is created later (on Show), by which point _s is set.
                if (_s != null && _s.BarClickThrough) cp.ExStyle |= WS_EX_LAYERED | WS_EX_TRANSPARENT;
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            _dpi = Native.DpiForWindow(Handle);
            AutoWidth();
        }

        // React to per-monitor DPI changes (moving across monitors or changing scale live).
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Native.WM_DPICHANGED)
            {
                _dpi = (short)((long)m.WParam & 0xFFFF);   // low word = new X DPI
                if (m.LParam != IntPtr.Zero)
                {
                    var r = (Rect)System.Runtime.InteropServices.Marshal.PtrToStructure(m.LParam, typeof(Rect));
                    Location = new Point(r.Left, r.Top);   // honor the shell's suggested position
                }
                AutoWidth();
                Invalidate();
                return;
            }
            base.WndProc(ref m);
        }

#pragma warning disable 0649 // filled by Marshal.PtrToStructure from the WM_DPICHANGED lParam
        private struct Rect { public int Left, Top, Right, Bottom; }
#pragma warning restore 0649

        public void ApplySettings()
        {
            BackColor = _s.BarBackColor;
            Opacity = Clamp(_s.BarOpacity, 10, 100) / 100.0;
            // Toggle click-through requires recreating the window handle.
            if (IsHandleCreated) RecreateHandle();
            AutoWidth();
            Invalidate();
        }

        public void UpdateSpeeds(double downBps, double upBps)
        {
            _down = SpeedFormatter.Full(downBps, _s.Unit);
            _up = SpeedFormatter.Full(upBps, _s.Unit);
            AutoWidth();
            Invalidate();
        }

        // --- DPI-scaled metrics ---
        private float FontPx() => _s.BarFontSize * _dpi / 72f;   // points -> device px at current DPI
        private int Pad() => Native.Scale(8, _dpi);
        private int Gap() => Native.Scale(10, _dpi);

        private bool GraphOn() => _s.ShowGraph && _history != null;
        private int GraphH() => GraphOn() ? Native.Scale(30, _dpi) : 0;

        private Font NewFont() => new Font(_s.BarFont, FontPx(), FontStyle.Regular, GraphicsUnit.Pixel);

        private void AutoWidth()
        {
            if (!IsHandleCreated) return;
            using (var g = CreateGraphics())
            using (var font = NewFont())
            {
                var d = g.MeasureString("↓ " + _down, font);
                var u = g.MeasureString("↑ " + _up, font);
                int pad = Pad();
                int w = pad + (int)Math.Ceiling(d.Width) + Gap() + (int)Math.Ceiling(u.Width) + pad;
                if (GraphOn()) w = Math.Max(w, Native.Scale(160, _dpi));
                int textH = Math.Max(Native.Scale(22, _dpi), (int)Math.Ceiling(Math.Max(d.Height, u.Height)) + Native.Scale(6, _dpi));
                int h = textH + GraphH();
                if (w != Width || h != Height) Size = new Size(w, h);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.HighQuality;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.Clear(_s.BarBackColor);

            int textAreaH = Height - GraphH();
            using (var font = NewFont())
            using (var downBrush = new SolidBrush(_s.BarDownColor))
            using (var upBrush = new SolidBrush(_s.BarUpColor))
            {
                float y = (textAreaH - font.GetHeight(g)) / 2f;
                string dText = "↓ " + _down;
                g.DrawString(dText, font, downBrush, Pad(), y);
                float dw = g.MeasureString(dText, font).Width;
                g.DrawString("↑ " + _up, font, upBrush, Pad() + dw + Gap(), y);
            }

            if (GraphOn())
            {
                int gp = Native.Scale(4, _dpi);
                var r = new Rectangle(gp, textAreaH, Width - 2 * gp, GraphH() - gp);
                DrawGraph(g, r);
            }
        }

        // Sparkline: download as a filled area, upload as a line, auto-scaled to the window peak.
        private void DrawGraph(Graphics g, Rectangle r)
        {
            if (r.Width < 4 || r.Height < 4) return;

            using (var axis = new Pen(Color.FromArgb(45, _s.BarDownColor)))
                g.DrawLine(axis, r.Left, r.Bottom, r.Right, r.Bottom);

            int cap = _history.Capacity;
            if (_gd == null || _gd.Length < cap) { _gd = new double[cap]; _gu = new double[cap]; }
            int n = _history.Snapshot(_gd, _gu);
            if (n < 2) return;

            double max = 1;
            for (int i = 0; i < n; i++)
            {
                if (_gd[i] > max) max = _gd[i];
                if (_gu[i] > max) max = _gu[i];
            }

            var prev = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float pw = Math.Max(1f, Native.Scale(1, _dpi));

            var dpts = new PointF[n];
            var upts = new PointF[n];
            for (int i = 0; i < n; i++)
            {
                float x = r.Left + (r.Width - 1f) * i / (n - 1);
                dpts[i] = new PointF(x, Y(r, _gd[i], max));
                upts[i] = new PointF(x, Y(r, _gu[i], max));
            }

            var poly = new PointF[n + 2];
            poly[0] = new PointF(dpts[0].X, r.Bottom);
            for (int i = 0; i < n; i++) poly[i + 1] = dpts[i];
            poly[n + 1] = new PointF(dpts[n - 1].X, r.Bottom);
            using (var fill = new SolidBrush(Color.FromArgb(70, _s.BarDownColor)))
                g.FillPolygon(fill, poly);
            using (var line = new Pen(_s.BarDownColor, pw))
                g.DrawLines(line, dpts);
            using (var line = new Pen(_s.BarUpColor, pw))
                g.DrawLines(line, upts);

            g.SmoothingMode = prev;
        }

        private static float Y(Rectangle r, double v, double max) =>
            r.Bottom - (float)(v / max) * (r.Height - 1);

        // --- hover: lets the app wake sampling while the cursor is over the bar ---
        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            _onHoverStart?.Invoke();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (!_dragging) _onHoverEnd?.Invoke();
        }

        // --- dragging ---
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left && !_s.BarLocked)
            {
                _dragging = true;
                _dragOffset = e.Location;
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_dragging)
                Location = new Point(Location.X + e.X - _dragOffset.X, Location.Y + e.Y - _dragOffset.Y);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (_dragging)
            {
                _dragging = false;
                _s.FloatX = Location.X;
                _s.FloatY = Location.Y;
                _persist?.Invoke();
            }
        }

        private void PlaceInitial()
        {
            if (_s.FloatX >= 0 && _s.FloatY >= 0 && OnAnyScreen(_s.FloatX, _s.FloatY))
            {
                Location = new Point(_s.FloatX, _s.FloatY);
                return;
            }
            // Default: bottom-right, nudged in from the tray/clock.
            var wa = Screen.PrimaryScreen.WorkingArea;
            Location = new Point(wa.Right - Width - 220, wa.Bottom - Height - 6);
        }

        private static bool OnAnyScreen(int x, int y)
        {
            var p = new Point(x + 10, y + 10);
            foreach (var scr in Screen.AllScreens)
                if (scr.Bounds.Contains(p)) return true;
            return false;
        }

        private static int Clamp(int v, int lo, int hi) => v < lo ? lo : (v > hi ? hi : v);
    }
}
