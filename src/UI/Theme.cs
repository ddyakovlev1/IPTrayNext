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
    }
}
