using System;
using System.Globalization;
using IPTray.System;

namespace IPTray.UI
{
    public enum Tone
    {
        Neutral,
        Success,
        Warning,
        Danger,
        Accent
    }

    public sealed class ProxyView
    {
        public bool Configured;
        public bool Enabled;
        public bool Running;
        public bool Blocked;
        public string Error = "";
        public int LocalPort = 18080;
    }

    public sealed class PanelTextResult
    {
        public string Text = "";
        public Tone Tone;
    }

    public sealed class ZoneText
    {
        public string Ip = "";
        public string Real = "";
    }

    public static class PanelText
    {
        public static PanelTextResult Ping(double? milliseconds)
        {
            PanelTextResult result = new PanelTextResult();
            if (!milliseconds.HasValue)
            {
                result.Text = "нет ответа";
                result.Tone = Tone.Danger;
                return result;
            }
            double value = milliseconds.Value;
            result.Text = Math.Round(value).ToString("0", CultureInfo.InvariantCulture) + " мс";
            if (value < 60)
                result.Tone = Tone.Success;
            else if (value < 120)
                result.Tone = Tone.Warning;
            else
                result.Tone = Tone.Danger;
            return result;
        }

        public static PanelTextResult Proxy(ProxyView view)
        {
            PanelTextResult result = new PanelTextResult();
            if (view == null || !view.Configured)
            {
                result.Text = "Настроить";
                result.Tone = Tone.Accent;
                return result;
            }
            if (view.Blocked)
            {
                result.Text = "Остановлен: нет туннеля Happ";
                result.Tone = Tone.Warning;
                return result;
            }
            if (!string.IsNullOrEmpty(view.Error))
            {
                result.Text = "Ошибка: " + view.Error;
                result.Tone = Tone.Danger;
                return result;
            }
            if (view.Enabled && view.Running)
            {
                result.Text = "127.0.0.1:" + view.LocalPort + " · работает";
                result.Tone = Tone.Success;
                return result;
            }
            if (view.Enabled)
            {
                result.Text = "Ошибка запуска";
                result.Tone = Tone.Danger;
                return result;
            }
            result.Text = "Выключен";
            result.Tone = Tone.Neutral;
            return result;
        }

        public static PanelTextResult ErrorState()
        {
            PanelTextResult result = new PanelTextResult();
            result.Text = "Не удалось получить IP";
            result.Tone = Tone.Danger;
            return result;
        }

        public static ZoneText Zone(string iana, int? offset, DateTime nowUtc, string realIana)
        {
            ZoneText result = new ZoneText();
            result.Ip = FormatZone(iana, offset, nowUtc, false);
            result.Real = FormatZone(realIana, null, nowUtc, true);
            return result;
        }

        private static string FormatZone(string iana, int? offset, DateTime time, bool real)
        {
            if (!string.IsNullOrEmpty(iana))
            {
                string windowsId = TzMap.WindowsId(iana);
                if (!string.IsNullOrEmpty(windowsId))
                {
                    try
                    {
                        TimeZoneInfo zone = TimeZoneInfo.FindSystemTimeZoneById(windowsId);
                        DateTime utc = DateTime.SpecifyKind(time, DateTimeKind.Utc);
                        DateTime local = TimeZoneInfo.ConvertTimeFromUtc(utc, zone);
                        return iana + " · " + local.ToString("HH:mm", CultureInfo.InvariantCulture);
                    }
                    catch
                    {
                    }
                }
            }

            if (offset.HasValue)
            {
                DateTime local = time.AddSeconds(offset.Value);
                return FormatOffset(offset.Value) + " · " + local.ToString("HH:mm", CultureInfo.InvariantCulture);
            }

            return "—";
        }

        private static string FormatOffset(int seconds)
        {
            bool negative = seconds < 0;
            int totalMinutes = Math.Abs(seconds) / 60;
            int hours = totalMinutes / 60;
            int minutes = totalMinutes % 60;
            return "UTC" + (negative ? "\u2212" : "+") +
                hours.ToString("00", CultureInfo.InvariantCulture) + ":" +
                minutes.ToString("00", CultureInfo.InvariantCulture);
        }
    }
}
