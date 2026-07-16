using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace TaskbarSpeedo
{
    /// <summary>
    /// A small "network monitor" flyout shown next to the tray icon on left-click: the current
    /// down/up speeds on top with a live speed graph beneath. It behaves like the Windows tray
    /// flyouts — it opens on click and closes when you click away (deactivate). The native tray
    /// tooltip can only show plain text, so this custom window is what carries the graph.
    /// </summary>
    public sealed class TrayPopup : Form
    {
        private readonly AppSettings _s;
        private readonly SpeedHistory _history;
        private string _down = "0", _up = "0";
        private int _dpi = 96;
        private double[] _gd, _gu;

        /// <summary>When the flyout was last hidden — used to make an icon click toggle it.</summary>
        public DateTime LastHiddenUtc { get; private set; } = DateTime.MinValue;

        public TrayPopup(AppSettings s, SpeedHistory history)
        {
            _s = s;
            _history = history;

            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            DoubleBuffered = true;
            BackColor = _s.BarBackColor;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        }

        protected override CreateParams CreateParams
        {
            get
            {
                const int WS_EX_TOOLWINDOW = 0x00000080;   // keep out of Alt-Tab
                const int WS_EX_TOPMOST = 0x00000008;
                var cp = base.CreateParams;
                cp.ExStyle |= WS_EX_TOOLWINDOW | WS_EX_TOPMOST;
                return cp;
            }
        }

        public void UpdateData(double downBps, double upBps)
        {
            _down = SpeedFormatter.Full(downBps, _s.Unit);
            _up = SpeedFormatter.Full(upBps, _s.Unit);
            if (IsHandleCreated && Visible) Invalidate();
        }

        /// <summary>Position the flyout above-left of <paramref name="anchor"/> (the cursor) and open it.</summary>
        public void ShowAt(Point anchor)
        {
            if (!IsHandleCreated) { var _ = Handle; }   // force handle so DPI/size are known
            _dpi = Native.DpiForWindow(Handle);
            Size = new Size(Native.Scale(220, _dpi), Native.Scale(104, _dpi));

            var wa = Screen.FromPoint(anchor).WorkingArea;
            int margin = Native.Scale(10, _dpi);
            int x = anchor.X - Width + margin;
            int y = anchor.Y - Height - margin;
            if (x < wa.Left) x = wa.Left;
            if (x + Width > wa.Right) x = wa.Right - Width;
            if (y < wa.Top) y = wa.Top;
            if (y + Height > wa.Bottom) y = wa.Bottom - Height;
            Location = new Point(x, y);

            BackColor = _s.BarBackColor;
            Invalidate();
            Show();
            Activate();   // take focus so clicking away deactivates and closes it
        }

        // Close when the user clicks anywhere else (standard flyout behavior).
        protected override void OnDeactivate(EventArgs e)
        {
            base.OnDeactivate(e);
            Hide();
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (!Visible) LastHiddenUtc = DateTime.UtcNow;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.HighQuality;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.Clear(_s.BarBackColor);

            int pad = Native.Scale(9, _dpi);
            float fontPx = 10.5f * _dpi / 72f;
            int textH;
            using (var font = new Font(_s.BarFont, fontPx, FontStyle.Regular, GraphicsUnit.Pixel))
            using (var downBrush = new SolidBrush(_s.BarDownColor))
            using (var upBrush = new SolidBrush(_s.BarUpColor))
            {
                string dText = "↓ " + _down;
                g.DrawString(dText, font, downBrush, pad, pad);
                float dw = g.MeasureString(dText, font).Width;
                g.DrawString("↑ " + _up, font, upBrush, pad + dw + Native.Scale(14, _dpi), pad);
                textH = pad + (int)Math.Ceiling(font.GetHeight(g)) + Native.Scale(5, _dpi);
            }

            var r = new Rectangle(pad, textH, Width - 2 * pad, Height - textH - pad);
            GraphRenderer.Draw(g, r, _history, _s.BarDownColor, _s.BarUpColor, _dpi, ref _gd, ref _gu);

            // Subtle 1px border so the flyout reads as a surface over the taskbar.
            using (var border = new Pen(Color.FromArgb(80, _s.BarDownColor)))
                g.DrawRectangle(border, 0, 0, Width - 1, Height - 1);
        }
    }
}
