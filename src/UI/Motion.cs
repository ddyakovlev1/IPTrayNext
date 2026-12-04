using System;
using System.Runtime.InteropServices;

namespace IPTray.UI
{
    public static class Motion
    {
        private const uint SPI_GETCLIENTAREAANIMATION = 0x1042;

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SystemParametersInfo(uint action, uint param, ref bool value, uint flags);

        public static bool AnimationsEnabled
        {
            get
            {
                try
                {
                    bool enabled = true;
                    if (SystemParametersInfo(SPI_GETCLIENTAREAANIMATION, 0, ref enabled, 0))
                        return enabled;
                }
                catch
                {
                }
                return true;
            }
        }

        public static double EaseOut(double t)
        {
            t = Clamp(t);
            return 1.0 - (1.0 - t) * (1.0 - t);
        }

        public static double EaseInOut(double t)
        {
            return CubicBezier(0.65, 0.0, 0.35, 1.0, Clamp(t));
        }

        public static double EaseSwitch(double t)
        {
            return CubicBezier(0.3, 0.7, 0.4, 1.0, Clamp(t));
        }

        private static double Clamp(double t)
        {
            if (t < 0.0) return 0.0;
            if (t > 1.0) return 1.0;
            return t;
        }

        // CSS cubic-bezier(x1, y1, x2, y2, x): solve t for x, then return y(t).
        private static double CubicBezier(double x1, double y1, double x2, double y2, double x)
        {
            if (x <= 0.0) return 0.0;
            if (x >= 1.0) return 1.0;

            double t = x;
            for (int i = 0; i < 8; i++)
            {
                double currentX = Bezier(t, 0.0, x1, x2, 1.0);
                double error = currentX - x;
                if (Math.Abs(error) < 0.00001)
                    break;
                double derivative = BezierDerivative(t, 0.0, x1, x2, 1.0);
                if (Math.Abs(derivative) < 0.00001)
                    break;
                t -= error / derivative;
                if (t < 0.0) t = 0.0;
                if (t > 1.0) t = 1.0;
            }

            double low = 0.0;
            double high = 1.0;
            if (Math.Abs(Bezier(t, 0.0, x1, x2, 1.0) - x) > 0.0001)
            {
                for (int i = 0; i < 20; i++)
                {
                    double mid = (low + high) / 2.0;
                    if (Bezier(mid, 0.0, x1, x2, 1.0) < x)
                        low = mid;
                    else
                        high = mid;
                }
                t = (low + high) / 2.0;
            }

            return Bezier(t, 0.0, y1, y2, 1.0);
        }

        private static double Bezier(double t, double p0, double p1, double p2, double p3)
        {
            double u = 1.0 - t;
            return u * u * u * p0 + 3.0 * u * u * t * p1 + 3.0 * u * t * t * p2 + t * t * t * p3;
        }

        private static double BezierDerivative(double t, double p0, double p1, double p2, double p3)
        {
            double u = 1.0 - t;
            return 3.0 * u * u * (p1 - p0) + 6.0 * u * t * (p2 - p1) + 3.0 * t * t * (p3 - p2);
        }
    }
}
