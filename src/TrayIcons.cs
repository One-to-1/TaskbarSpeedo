using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace TaskbarSpeedo
{
    /// <summary>Draws speed text into small bitmaps sized for the notification area.</summary>
    internal static class IconRenderer
    {
        private const string DownArrow = "↓"; // ↓
        private const string UpArrow = "↑";   // ↑

        /// <summary>Combined tray icon: download row (↓) over upload row (↑).</summary>
        public static Bitmap RenderCombined(int size, string down, string up,
                                            Color downColor, Color upColor, Color back, string fontName)
        {
            var bmp = new Bitmap(size, size);
            using (var g = MakeGraphics(bmp, back))
            {
                float half = size / 2f;
                DrawRow(g, new RectangleF(0, 0, size, half), DownArrow, down, downColor, fontName);
                DrawRow(g, new RectangleF(0, half, size, half), UpArrow, up, upColor, fontName);
            }
            return bmp;
        }

        /// <summary>Single directional tray icon (used per-icon in Dual mode): arrow + value.</summary>
        public static Bitmap RenderDirectional(int size, bool isDown, string value, Color color, Color back, string fontName)
        {
            var bmp = new Bitmap(size, size);
            using (var g = MakeGraphics(bmp, back))
                DrawRow(g, new RectangleF(0, 0, size, size), isDown ? DownArrow : UpArrow, value, color, fontName);
            return bmp;
        }

        /// <summary>
        /// A static up/down arrows glyph. Direction is always clear, it stays crisp at any tray
        /// size, and the live speed rides in the tooltip on hover — the most legible tray option.
        /// </summary>
        public static Bitmap RenderGlyph(int size, Color color, Color back)
        {
            var bmp = new Bitmap(size, size);
            using (var g = MakeGraphics(bmp, back))
            using (var brush = new SolidBrush(color))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                float m = size * 0.12f;
                float gap = size * 0.12f;
                float colW = (size - 2 * m - gap) / 2f;
                float h = size - 2 * m;
                DrawArrow(g, brush, m, m, colW, h, true);               // download: left, points down
                DrawArrow(g, brush, m + colW + gap, m, colW, h, false); // upload: right, points up
            }
            return bmp;
        }

        // A filled arrow (stem + triangular head) inside the given rect.
        private static void DrawArrow(Graphics g, Brush brush, float x, float y, float w, float h, bool down)
        {
            float stemW = w * 0.38f;
            float headH = h * 0.44f;
            float cx = x + w / 2f;
            if (down)
            {
                g.FillRectangle(brush, cx - stemW / 2f, y, stemW, h - headH + stemW * 0.2f);
                g.FillPolygon(brush, new[]
                {
                    new PointF(x, y + h - headH),
                    new PointF(x + w, y + h - headH),
                    new PointF(cx, y + h)
                });
            }
            else
            {
                g.FillPolygon(brush, new[]
                {
                    new PointF(x, y + headH),
                    new PointF(x + w, y + headH),
                    new PointF(cx, y)
                });
                g.FillRectangle(brush, cx - stemW / 2f, y + headH - stemW * 0.2f, stemW, h - headH + stemW * 0.2f);
            }
        }

        private static Graphics MakeGraphics(Bitmap bmp, Color back)
        {
            var g = Graphics.FromImage(bmp);
            g.SmoothingMode = SmoothingMode.HighQuality;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            if (back.A == 0) g.Clear(Color.Transparent);
            else g.Clear(back);
            return g;
        }

        // A row = a narrow arrow zone on the left + the value filling the rest. Keeping the arrow
        // zone small lets the (width-limited) number use as much of the square as possible.
        private static void DrawRow(Graphics g, RectangleF rect, string arrow, string value, Color color, string fontName)
        {
            float arrowW = rect.Width * 0.30f;
            var arrowRect = new RectangleF(rect.X, rect.Y, arrowW, rect.Height);
            var valueRect = new RectangleF(rect.X + arrowW, rect.Y, rect.Width - arrowW, rect.Height);
            DrawFit(g, arrow, fontName, color, arrowRect, 0.82f);
            DrawFit(g, value, fontName, color, valueRect, 0.98f);
        }

        // Draw text as large as fits: start at heightFrac of the rect height, then shrink only if
        // too wide. A contrast-aware outline keeps it legible over the semi-transparent taskbar.
        private static void DrawFit(Graphics g, string text, string fontName, Color color, RectangleF rect, float heightFrac)
        {
            if (string.IsNullOrEmpty(text)) return;
            var fmt = StringFormat.GenericTypographic;
            fmt.Alignment = StringAlignment.Center;
            fmt.LineAlignment = StringAlignment.Center;
            fmt.FormatFlags |= StringFormatFlags.NoWrap;

            float px = Math.Max(5f, rect.Height * heightFrac);
            using (var probe = new Font(fontName, px, FontStyle.Regular, GraphicsUnit.Pixel))
            {
                SizeF sz = g.MeasureString(text, probe, PointF.Empty, fmt);
                if (sz.Width > rect.Width && sz.Width > 0)
                    px = Math.Max(5f, px * (rect.Width / sz.Width));
            }

            // Outline contrasts with the text: dark halo behind light text, light halo behind dark.
            double lum = (0.299 * color.R + 0.587 * color.G + 0.114 * color.B) / 255.0;
            Color halo = lum > 0.55 ? Color.FromArgb(150, 0, 0, 0) : Color.FromArgb(150, 255, 255, 255);

            using (var f = new Font(fontName, px, FontStyle.Regular, GraphicsUnit.Pixel))
            using (var hb = new SolidBrush(halo))
            using (var cb = new SolidBrush(color))
            {
                float o = Math.Max(0.6f, px * 0.05f);
                g.DrawString(text, f, hb, new RectangleF(rect.X + o, rect.Y + o, rect.Width, rect.Height), fmt);
                g.DrawString(text, f, hb, new RectangleF(rect.X - o, rect.Y + o, rect.Width, rect.Height), fmt);
                g.DrawString(text, f, cb, rect, fmt);
            }
        }
    }

    /// <summary>
    /// Wraps a single <see cref="NotifyIcon"/> and swaps its image safely: the previous
    /// native HICON is destroyed only after the new one is in place, so the tray never
    /// leaks GDI handles across per-second updates.
    /// </summary>
    internal sealed class ManagedNotifyIcon : IDisposable
    {
        private readonly NotifyIcon _ni;
        private IntPtr _hicon = IntPtr.Zero;
        private Icon _icon;

        public ManagedNotifyIcon(ContextMenuStrip menu)
        {
            _ni = new NotifyIcon { Visible = false, ContextMenuStrip = menu };
        }

        public NotifyIcon Raw => _ni;
        public bool Visible { get { return _ni.Visible; } set { _ni.Visible = value; } }
        public string Text
        {
            get { return _ni.Text; }
            set { _ni.Text = value != null && value.Length > 63 ? value.Substring(0, 63) : value; }
        }

        /// <summary>Assign a freshly rendered bitmap as the icon image; disposes the bitmap.</summary>
        public void SetImage(Bitmap bmp)
        {
            IntPtr newHicon = bmp.GetHicon();
            var newIcon = Icon.FromHandle(newHicon);   // does not own the handle

            var oldIcon = _icon;
            var oldHicon = _hicon;

            _icon = newIcon;
            _hicon = newHicon;
            _ni.Icon = _icon;

            if (oldIcon != null) oldIcon.Dispose();
            if (oldHicon != IntPtr.Zero) Native.DestroyIcon(oldHicon);
            bmp.Dispose();
        }

        public void Dispose()
        {
            _ni.Visible = false;
            _ni.Icon = null;
            if (_icon != null) { _icon.Dispose(); _icon = null; }
            if (_hicon != IntPtr.Zero) { Native.DestroyIcon(_hicon); _hicon = IntPtr.Zero; }
            _ni.Dispose();
        }
    }
}
