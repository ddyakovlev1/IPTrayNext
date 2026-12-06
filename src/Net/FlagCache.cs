using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using IPTray.UI;

namespace IPTray.Net
{
    public static class FlagCache
    {
        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool DestroyIcon(IntPtr hIcon);

        static FlagCache()
        {
            try
            {
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            }
            catch
            {
            }
        }

        public static bool ValidCode(string code)
        {
            if (code == null || code.Length != 2)
                return false;
            char a = code[0];
            char b = code[1];
            return ((a >= 'a' && a <= 'z') || (a >= 'A' && a <= 'Z')) &&
                   ((b >= 'a' && b <= 'z') || (b >= 'A' && b <= 'Z'));
        }

        public static string PathFor(string directory, string code)
        {
            return Path.Combine(directory, code.ToLowerInvariant() + ".png");
        }

        public static string Fetch(string code, string directory, string proxyUrl = null, int timeoutMs = 5000)
        {
            if (!ValidCode(code) || string.IsNullOrEmpty(directory))
                return null;

            string path = PathFor(directory, code);
            try
            {
                if (File.Exists(path) && new FileInfo(path).Length > 0)
                    return path;

                string url = "https://flagcdn.com/w80/" + code.ToLowerInvariant() + ".png";
                HttpWebRequest request = (HttpWebRequest)WebRequest.Create(url);
                request.AllowAutoRedirect = false;
                request.Timeout = timeoutMs;
                request.ReadWriteTimeout = timeoutMs;
                request.UserAgent = "IPTray/1.0";
                request.Proxy = proxyUrl == null ? null : new WebProxy(proxyUrl);

                using (HttpWebResponse response = (HttpWebResponse)request.GetResponse())
                {
                    int status = (int)response.StatusCode;
                    if (status < 200 || status >= 300)
                        return null;
                    using (Stream stream = response.GetResponseStream())
                    using (MemoryStream memory = new MemoryStream())
                    {
                        stream.CopyTo(memory);
                        byte[] data = memory.ToArray();
                        if (data.Length == 0)
                            return null;
                        Directory.CreateDirectory(directory);
                        string temp = path + ".tmp";
                        File.WriteAllBytes(temp, data);
                        if (File.Exists(path))
                            File.Replace(temp, path, null);
                        else
                            File.Move(temp, path);
                    }
                }
                return path;
            }
            catch
            {
                try
                {
                    string temp = path + ".tmp";
                    if (File.Exists(temp))
                        File.Delete(temp);
                }
                catch
                {
                }
                return null;
            }
        }

        public static Icon LoadIcon(string path, int size)
        {
            return LoadIcon(path, size, null, false);
        }

        public static Icon LoadIcon(string path, int size, Color? border)
        {
            return LoadIcon(path, size, border, false);
        }

        public static Icon LoadIcon(string path, int size, Color? border, bool warning)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path) || size <= 0)
                return null;

            try
            {
                using (Image source = Image.FromFile(path))
                using (Bitmap bitmap = new Bitmap(size, size))
                {
                    using (Graphics g = Graphics.FromImage(bitmap))
                    {
                        g.SmoothingMode = SmoothingMode.AntiAlias;
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                        g.Clear(Color.Transparent);
                        float scale = Math.Min((float)size / source.Width, (float)size / source.Height);
                        int width = Math.Max(1, (int)Math.Round(source.Width * scale));
                        int height = Math.Max(1, (int)Math.Round(source.Height * scale));
                        int x = (size - width) / 2;
                        int y = (size - height) / 2;
                        g.DrawImage(source, x, y, width, height);
                        if (border.HasValue)
                        {
                            using (Pen pen = new Pen(border.Value, 1f))
                                g.DrawRectangle(pen, x, y, width - 1, height - 1);
                        }
                        if (warning)
                            TrayBadge.Draw(g, size);
                    }

                    IntPtr handle = bitmap.GetHicon();
                    try
                    {
                        using (Icon temporary = Icon.FromHandle(handle))
                            return new Icon(temporary, size, size);
                    }
                    finally
                    {
                        DestroyIcon(handle);
                    }
                }
            }
            catch
            {
                return null;
            }
        }
    }
}
