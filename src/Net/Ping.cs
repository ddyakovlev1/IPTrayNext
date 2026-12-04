using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace IPTray.Net
{
    public static class Ping
    {
        private const int Count = 4;
        private const int TimeoutMs = 1000;
        private static readonly Regex TimePattern = new Regex(
            @"(?:time|время)\s*([=<])\s*(\d+(?:[.,]\d+)?)\s*(?:ms|мс)",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        public static double? Parse(string output)
        {
            MatchCollection matches = TimePattern.Matches(output ?? "");
            if (matches.Count == 0)
                return null;

            double sum = 0;
            for (int i = 0; i < matches.Count; i++)
            {
                string op = matches[i].Groups[1].Value;
                string text = matches[i].Groups[2].Value.Replace(',', '.');
                double value;
                if (op == "<")
                    value = 1.0;
                else if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value))
                    continue;
                sum += value;
            }
            return sum / matches.Count;
        }

        public static double? Measure()
        {
            try
            {
                string pingExe = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.System),
                    "ping.exe");
                ProcessStartInfo info = new ProcessStartInfo();
                info.FileName = pingExe;
                info.Arguments = "-n " + Count + " -w " + TimeoutMs + " 1.1.1.1";
                info.UseShellExecute = false;
                info.CreateNoWindow = true;
                info.RedirectStandardOutput = true;
                try
                {
                    info.StandardOutputEncoding = Encoding.GetEncoding(CultureInfo.CurrentCulture.TextInfo.OEMCodePage);
                }
                catch
                {
                    info.StandardOutputEncoding = Encoding.Default;
                }

                using (Process process = Process.Start(info))
                {
                    if (process == null)
                        return null;
                    string output = process.StandardOutput.ReadToEnd();
                    if (!process.WaitForExit(Count * TimeoutMs + 3000))
                    {
                        try { process.Kill(); }
                        catch { }
                        return null;
                    }
                    return Parse(output);
                }
            }
            catch
            {
                return null;
            }
        }
    }
}
