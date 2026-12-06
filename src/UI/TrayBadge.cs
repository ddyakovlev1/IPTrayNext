using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace IPTray.UI
{
    // Red exclamation badge drawn into the bottom-right corner of a tray
    // icon. Kept in UI so both the flag and the app icon use one geometry.
    public static class TrayBadge
    {
        public static void Draw(Graphics g, int size)
        {
            if (g == null || size <= 0)
                return;

            int diameter = Math.Max(7, (int)Math.Round(size * 14f / 32f));
            diameter = Math.Min(diameter, size);
            float x = Math.Max(0, size - diameter - 1);
            float y = Math.Max(0, size - diameter - 1);

            SmoothingMode old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            try
            {
                using (SolidBrush red = new SolidBrush(Tokens.Danger))
                    g.FillEllipse(red, x, y, diameter, diameter);

                using (Pen ring = new Pen(Tokens.Bg, 1f))
                {
                    ring.Alignment = PenAlignment.Inset;
                    g.DrawEllipse(ring, x, y, diameter, diameter);
                }

                float cx = x + diameter / 2f;
                float barWidth = Math.Max(1.5f, diameter * 0.16f);
                using (Pen bar = new Pen(Tokens.OnAccent, barWidth))
                {
                    bar.StartCap = LineCap.Round;
                    bar.EndCap = LineCap.Round;
                    g.DrawLine(bar, cx, y + diameter * 0.27f, cx, y + diameter * 0.56f);
                }

                float dot = Math.Max(1.5f, diameter * 0.15f);
                using (SolidBrush white = new SolidBrush(Tokens.OnAccent))
                    g.FillEllipse(white, cx - dot / 2f, y + diameter * 0.73f - dot / 2f, dot, dot);
            }
            finally
            {
                g.SmoothingMode = old;
            }
        }
    }
}
