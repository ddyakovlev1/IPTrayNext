using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using System.Web.Script.Serialization;

namespace IPTray.Net
{
    public sealed class GeoException : Exception
    {
        public GeoException(string message) : base(message)
        {
        }

        public GeoException(string message, Exception inner) : base(message, inner)
        {
        }
    }

    public static class IpClient
    {
        private const string ApiUrl = "https://ipwho.is/?lang=ru";

        static IpClient()
        {
            try
            {
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            }
            catch
            {
            }
        }

        public static IpInfo Fetch(string proxyUrl = null, int timeoutMs = 5000)
        {
            try
            {
                HttpWebRequest request = (HttpWebRequest)WebRequest.Create(ApiUrl);
                request.AllowAutoRedirect = false;
                request.Timeout = timeoutMs;
                request.ReadWriteTimeout = timeoutMs;
                request.UserAgent = "IPTray/1.0";
                request.Proxy = proxyUrl == null ? null : new WebProxy(proxyUrl);

                using (HttpWebResponse response = (HttpWebResponse)request.GetResponse())
                {
                    int status = (int)response.StatusCode;
                    if (status >= 300 && status < 400)
                        throw new GeoException("Сервис ipwho.is вернул HTTP " + status);
                    if (status != 200)
                        throw new GeoException("Сервис ipwho.is вернул HTTP " + status);

                    using (StreamReader reader = new StreamReader(response.GetResponseStream(), Encoding.UTF8))
                        return Parse(reader.ReadToEnd());
                }
            }
            catch (GeoException)
            {
                throw;
            }
            catch (Exception ex)
            {
                throw new GeoException("Не удалось получить ответ от ipwho.is", ex);
            }
        }

        public static IpInfo Parse(string json)
        {
            try
            {
                Dictionary<string, object> root = new JavaScriptSerializer().DeserializeObject(json) as Dictionary<string, object>;
                if (root == null)
                    throw new GeoException("Сервис ipwho.is не подтвердил успешный запрос");

                object success;
                if (!root.TryGetValue("success", out success) || !(success is bool) || !(bool)success)
                    throw new GeoException("Сервис ipwho.is не подтвердил успешный запрос");

                string ip = GetString(root, "ip");
                if (string.IsNullOrEmpty(ip))
                    throw new GeoException("В ответе ipwho.is отсутствует IP");

                IpInfo info = new IpInfo();
                info.Ip = ip.Trim();
                info.Country = GetString(root, "country");
                info.CountryCode = GetString(root, "country_code").ToUpperInvariant();
                info.City = GetString(root, "city");

                object timezoneObject;
                if (root.TryGetValue("timezone", out timezoneObject))
                {
                    Dictionary<string, object> timezone = timezoneObject as Dictionary<string, object>;
                    if (timezone != null)
                    {
                        info.TimeZone = GetString(timezone, "id");
                        object offset;
                        if (timezone.TryGetValue("offset", out offset) && offset != null)
                        {
                            try { info.TimeZoneOffset = Convert.ToInt32(offset); }
                            catch { info.TimeZoneOffset = null; }
                        }
                    }
                }
                return info;
            }
            catch (GeoException)
            {
                throw;
            }
            catch (Exception ex)
            {
                throw new GeoException("Не удалось разобрать ответ ipwho.is", ex);
            }
        }

        private static string GetString(Dictionary<string, object> dict, string key)
        {
            object value;
            if (!dict.TryGetValue(key, out value) || value == null)
                return "";
            return Convert.ToString(value);
        }
    }
}
