using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace IPTray.UI
{
    public enum LucideIcon
    {
        Check,
        X,
        RefreshCw,
        Settings,
        Copy,
        Eye,
        EyeOff,
        Globe,
        Plus,
        ArrowUp
    }

    public static class Lucide
    {
        public static void Draw(Graphics g, RectangleF bounds, Color color, LucideIcon icon)
        {
            using (GraphicsPath path = Build(icon))
            using (Matrix matrix = new Matrix())
            {
                matrix.Translate(bounds.X, bounds.Y);
                matrix.Scale(bounds.Width / 24f, bounds.Height / 24f);
                path.Transform(matrix);

                SmoothingMode old = g.SmoothingMode;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (Pen pen = new Pen(color, Math.Max(1.25f, Tokens.IconStroke * bounds.Width / 24f)))
                {
                    pen.StartCap = LineCap.Round;
                    pen.EndCap = LineCap.Round;
                    pen.LineJoin = LineJoin.Round;
                    g.DrawPath(pen, path);
                }
                g.SmoothingMode = old;
            }
        }

        private static GraphicsPath Build(LucideIcon icon)
        {
            GraphicsPath p = new GraphicsPath();
            switch (icon)
            {
                case LucideIcon.Check:
                    p.StartFigure();
                    p.AddLines(new PointF[] { new PointF(20, 6), new PointF(9, 17), new PointF(4, 12) });
                    break;
                case LucideIcon.X:
                    p.StartFigure(); p.AddLine(18, 6, 6, 18);
                    p.StartFigure(); p.AddLine(6, 6, 18, 18);
                    break;
                case LucideIcon.Plus:
                    p.StartFigure(); p.AddLine(5, 12, 19, 12);
                    p.StartFigure(); p.AddLine(12, 5, 12, 19);
                    break;
                case LucideIcon.ArrowUp:
                    p.StartFigure(); p.AddLine(12, 19, 12, 5);
                    p.StartFigure(); p.AddLines(new PointF[] { new PointF(5, 12), new PointF(12, 5), new PointF(19, 12) });
                    break;
                case LucideIcon.RefreshCw:
                    p.StartFigure(); p.AddArc(4, 4, 16, 16, -55, 300);
                    p.StartFigure(); p.AddLines(new PointF[] { new PointF(20, 3), new PointF(20, 9), new PointF(14, 9) });
                    break;
                case LucideIcon.Settings:
                    p.StartFigure(); p.AddEllipse(9, 9, 6, 6);
                    p.StartFigure(); p.AddArc(5.5f, 5.5f, 13, 13, 0, 360);
                    for (int i = 0; i < 8; i++)
                    {
                        double a = i * Math.PI / 4.0;
                        float x1 = 12f + (float)Math.Cos(a) * 7.2f;
                        float y1 = 12f + (float)Math.Sin(a) * 7.2f;
                        float x2 = 12f + (float)Math.Cos(a) * 9.4f;
                        float y2 = 12f + (float)Math.Sin(a) * 9.4f;
                        p.StartFigure(); p.AddLine(x1, y1, x2, y2);
                    }
                    break;
                case LucideIcon.Copy:
                    p.StartFigure(); p.AddRectangle(new RectangleF(8, 8, 12, 12));
                    p.StartFigure(); p.AddRectangle(new RectangleF(4, 4, 12, 12));
                    break;
                case LucideIcon.Eye:
                    p.StartFigure();
                    p.AddBezier(2, 12, 6, 6, 18, 6, 22, 12);
                    p.AddBezier(18, 18, 6, 18, 2, 12, 2, 12);
                    p.StartFigure(); p.AddEllipse(9, 9, 6, 6);
                    break;
                case LucideIcon.EyeOff:
                    p.StartFigure();
                    p.AddBezier(2, 12, 6, 6, 18, 6, 22, 12);
                    p.AddBezier(18, 18, 6, 18, 2, 12, 2, 12);
                    p.StartFigure(); p.AddEllipse(9, 9, 6, 6);
                    p.StartFigure(); p.AddLine(3, 3, 21, 21);
                    break;
                case LucideIcon.Globe:
                    p.StartFigure(); p.AddEllipse(3, 3, 18, 18);
                    p.StartFigure(); p.AddEllipse(8, 3, 8, 18);
                    p.StartFigure(); p.AddLine(3, 12, 21, 12);
                    break;
            }
            return p;
        }
    }
}
