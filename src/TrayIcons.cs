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
        /// <summary>Two stacked lines (download over upload) for the Combined tray mode.</summary>
        public static Bitmap RenderCombined(int size, string top, string bottom,
                                            Color topColor, Color bottomColor, Color back, string fontName)
        {
            var bmp = new Bitmap(size, size);
            using (var g = MakeGraphics(bmp, back))
            {
                float half = size / 2f;
                float fontPx = size * 0.46f;
                using (var font = new Font(fontName, fontPx, FontStyle.Regular, GraphicsUnit.Pixel))
                {
                    DrawFitted(g, top, font, topColor, new RectangleF(0, 0, size, half));
                    DrawFitted(g, bottom, font, bottomColor, new RectangleF(0, half, size, half));
                }
            }
            return bmp;
        }

        /// <summary>Single centered value (used per-icon in Dual mode).</summary>
        public static Bitmap RenderSingle(int size, string text, Color color, Color back, string fontName)
        {
            var bmp = new Bitmap(size, size);
            using (var g = MakeGraphics(bmp, back))
            {
                float fontPx = size * 0.62f;
                using (var font = new Font(fontName, fontPx, FontStyle.Regular, GraphicsUnit.Pixel))
                    DrawFitted(g, text, font, color, new RectangleF(0, 0, size, size));
            }
            return bmp;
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

        // Draw centered text, shrinking the font if the string is too wide, with a subtle
        // shadow so it stays legible over light or dark taskbars.
        private static void DrawFitted(Graphics g, string text, Font font, Color color, RectangleF rect)
        {
            if (string.IsNullOrEmpty(text)) return;
            var fmt = StringFormat.GenericTypographic;
            fmt.Alignment = StringAlignment.Center;
            fmt.LineAlignment = StringAlignment.Center;
            fmt.FormatFlags |= StringFormatFlags.NoWrap;

            Font f = font;
            bool ownFont = false;
            SizeF sz = g.MeasureString(text, f, PointF.Empty, fmt);
            if (sz.Width > rect.Width && sz.Width > 0)
            {
                float scale = rect.Width / sz.Width;
                f = new Font(font.FontFamily, Math.Max(4f, font.Size * scale), font.Style, GraphicsUnit.Pixel);
                ownFont = true;
            }

            var shadow = Color.FromArgb(Math.Min(200, (int)color.A), 0, 0, 0);
            using (var sb = new SolidBrush(shadow))
                g.DrawString(text, f, sb, new RectangleF(rect.X + 0.6f, rect.Y + 0.6f, rect.Width, rect.Height), fmt);
            using (var cb = new SolidBrush(color))
                g.DrawString(text, f, cb, rect, fmt);

            if (ownFont) f.Dispose();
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
