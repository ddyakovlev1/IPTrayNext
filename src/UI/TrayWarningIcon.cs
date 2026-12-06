using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace IPTray.UI
{
    // Full-size warning icon: red circle with a white exclamation mark.
    // Used instead of the flag/globe while proxy mode is off.
    public static class TrayWarningIcon
    {
        public static void Draw(Graphics g, int size)
        {
            if (g == null || size <= 0)
                return;

            SmoothingMode old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            try
            {
                RectangleF circle = new RectangleF(0.5f, 0.5f, size - 1f, size - 1f);
                using (SolidBrush red = new SolidBrush(Tokens.Danger))
                    g.FillEllipse(red, circle);
                using (Pen ring = new Pen(Tokens.Bg, 1f))
                {
                    ring.Alignment = PenAlignment.Inset;
                    g.DrawEllipse(ring, circle);
                }

                float cx = size / 2f;
                float barWidth = Math.Max(1.5f, size * 0.11f);
                using (Pen bar = new Pen(Tokens.OnAccent, barWidth))
                {
                    bar.StartCap = LineCap.Round;
                    bar.EndCap = LineCap.Round;
                    g.DrawLine(bar, cx, size * 0.28f, cx, size * 0.55f);
                }

                float dot = Math.Max(1.5f, size * 0.10f);
                using (SolidBrush white = new SolidBrush(Tokens.OnAccent))
                    g.FillEllipse(white, cx - dot / 2f, size * 0.72f - dot / 2f, dot, dot);
            }
            finally
            {
                g.SmoothingMode = old;
            }
        }
    }
}
