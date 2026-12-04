using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace IPTray.UI
{
    public static class Theme
    {
        public static int S(int px, float scale)
        {
            return (int)Math.Round(px * scale);
        }

        public static GraphicsPath RoundRect(RectangleF bounds, float radius)
        {
            float d = Math.Min(radius * 2f, Math.Min(bounds.Width, bounds.Height));
            GraphicsPath path = new GraphicsPath();
            if (d <= 0f)
            {
                path.AddRectangle(bounds);
                path.CloseFigure();
                return path;
            }
            path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
            path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
            path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
            path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        public static Font Font(float size, FontStyle style)
        {
            return CreateFont(Tokens.FontSans, size, style);
        }

        public static Font Mono(float size, FontStyle style)
        {
            return CreateFont("Consolas", size, style, "Courier New");
        }

        private static Font CreateFont(string family, float size, FontStyle style, string fallback = null)
        {
            try
            {
                using (new FontFamily(family))
                {
                    return new Font(family, size, style, GraphicsUnit.Point);
                }
            }
            catch
            {
                string alt = fallback ?? Tokens.FontSansFallback;
                return new Font(alt, size, style, GraphicsUnit.Point);
            }
        }

        public static TextRenderingHint TextHint
        {
            get { return TextRenderingHint.ClearTypeGridFit; }
        }

        private static Bitmap _appIconBitmap;
        private static Icon _appIcon;
        private static Bitmap _globeBitmap;
        private static Icon _globeIcon;

        public static Icon AppIcon()
        {
            if (_appIcon != null)
                return _appIcon;

            _appIconBitmap = new Bitmap(32, 32);
            using (Graphics g = Graphics.FromImage(_appIconBitmap))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);
                using (GraphicsPath tile = RoundRect(new RectangleF(0, 0, 31, 31), 7))
                using (SolidBrush brush = new SolidBrush(Tokens.Surface2))
                    g.FillPath(brush, tile);
                Lucide.Draw(g, new RectangleF(7, 7, 18, 18), Tokens.Accent, LucideIcon.Globe);
            }
            _appIcon = Icon.FromHandle(_appIconBitmap.GetHicon());
            return _appIcon;
        }

        public static Icon GlobeIcon(int size)
        {
            if (_globeIcon != null)
                return _globeIcon;

            _globeBitmap = new Bitmap(32, 32);
            using (Graphics g = Graphics.FromImage(_globeBitmap))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);
                Lucide.Draw(g, new RectangleF(4, 4, 24, 24), Tokens.Accent, LucideIcon.Globe);
            }
            _globeIcon = Icon.FromHandle(_globeBitmap.GetHicon());
            return _globeIcon;
        }
    }
}
