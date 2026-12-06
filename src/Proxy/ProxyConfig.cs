using System;
using System.Collections.Generic;
using IPTray.Security;
using IPTray.System;

namespace IPTray.Proxy
{
    public sealed class ProxyConfig
    {
        public bool Enabled;
        public string Type = "socks5";
        public string Host = "";
        public int Port;
        public string Username = "";
        public string Password = "";
        public int LocalPort = 18080;
        public bool IgnoreRu;
        public Dictionary<string, string> Routes = new Dictionary<string, string>();

        public bool IsConfigured()
        {
            return !string.IsNullOrEmpty((Host ?? "").Trim()) && Port > 0 && Port <= 65535;
        }

        public string HttpUrl()
        {
            return "http://127.0.0.1:" + LocalPort;
        }

        public static ProxyConfig Parse(string text)
        {
            string raw = (text ?? "").Trim();
            if (raw.Length == 0)
                throw new FormatException("Строка прокси пуста");

            string type = "socks5";
            int schemeEnd = raw.IndexOf("://", StringComparison.Ordinal);
            if (schemeEnd >= 0)
            {
                string scheme = raw.Substring(0, schemeEnd).ToLowerInvariant();
                raw = raw.Substring(schemeEnd + 3);
                if (scheme == "socks5" || scheme == "socks5h" || scheme == "socks")
                    type = "socks5";
                else if (scheme == "http" || scheme == "https")
                    type = "http";
                else
                    throw new FormatException("Неизвестная схема прокси: " + scheme);
            }

            string username = "";
            string password = "";
            string host;
            int port;

            int at = raw.LastIndexOf('@');
            if (at >= 0)
            {
                string credentials = raw.Substring(0, at);
                string hostPort = raw.Substring(at + 1);
                int colon = credentials.IndexOf(':');
                if (colon >= 0)
                {
                    username = credentials.Substring(0, colon);
                    password = credentials.Substring(colon + 1);
                }
                else
                {
                    username = credentials;
                }
                username = Uri.UnescapeDataString(username);
                password = Uri.UnescapeDataString(password);
                SplitHostPort(hostPort, out host, out port);
            }
            else if (raw.StartsWith("[", StringComparison.Ordinal) || Count(raw, ':') == 1)
            {
                SplitHostPort(raw, out host, out port);
            }
            else
            {
                string[] parts = raw.Split(':');
                if (parts.Length != 4)
                    throw new FormatException("Ожидается user:pass@host:port или host:port");
                host = parts[0].Trim();
                port = ParsePort(parts[1]);
                username = parts[2];
                password = parts[3];
            }

            ProxyConfig config = new ProxyConfig();
            config.Type = type;
            config.Host = host;
            config.Port = port;
            config.Username = username;
            config.Password = password;
            return config;
        }

        private static int Count(string text, char value)
        {
            int count = 0;
            for (int i = 0; i < text.Length; i++)
                if (text[i] == value)
                    count++;
            return count;
        }

        private static void SplitHostPort(string value, out string host, out int port)
        {
            value = (value ?? "").Trim();
            string portText;
            if (value.StartsWith("[", StringComparison.Ordinal))
            {
                int end = value.IndexOf("]:", StringComparison.Ordinal);
                if (end < 0)
                    throw new FormatException("Не удалось разобрать адрес прокси");
                host = value.Substring(1, end - 1).Trim();
                portText = value.Substring(end + 2);
            }
            else
            {
                int colon = value.LastIndexOf(':');
                if (colon < 0)
                    throw new FormatException("Не удалось разобрать адрес прокси");
                host = value.Substring(0, colon).Trim();
                portText = value.Substring(colon + 1);
            }
            if (host.Length == 0 || portText.Trim().Length == 0)
                throw new FormatException("Не удалось разобрать адрес прокси");
            port = ParsePort(portText);
        }

        private static int ParsePort(string text)
        {
            int port;
            if (!int.TryParse(text.Trim(), out port))
                throw new FormatException("Порт прокси должен быть числом");
            if (port < 1 || port > 65535)
                throw new FormatException("Порт прокси должен быть в диапазоне 1–65535");
            return port;
        }

        public List<string> Validate()
        {
            List<string> errors = new List<string>();
            if (Type != "socks5" && Type != "http")
                errors.Add("Неизвестный тип прокси");

            string host = (Host ?? "").Trim();
            if (host.Length == 0)
            {
                errors.Add("Укажите адрес прокси");
            }
            else if (host.Contains("://") || host.Contains("/") || ContainsWhitespace(host))
            {
                errors.Add("Адрес прокси должен быть без схемы и пробелов");
            }

            if (Port < 1 || Port > 65535)
                errors.Add("Порт прокси должен быть в диапазоне 1–65535");
            if (LocalPort < 1 || LocalPort > 65535)
                errors.Add("Локальный порт должен быть в диапазоне 1–65535");
            if (LocalPort == Port && (host == "127.0.0.1" || host == "localhost" || host == "::1"))
                errors.Add("Локальный порт совпадает с портом прокси");
            return errors;
        }

        private static bool ContainsWhitespace(string text)
        {
            for (int i = 0; i < text.Length; i++)
                if (char.IsWhiteSpace(text[i]))
                    return true;
            return false;
        }

        public static ProxyConfig FromSettings(ProxySettings settings)
        {
            ProxyConfig config = new ProxyConfig();
            if (settings == null)
                return config;
            config.Enabled = settings.Enabled;
            config.Type = string.IsNullOrEmpty(settings.Type) ? "socks5" : settings.Type;
            config.Host = settings.Host ?? "";
            config.Port = settings.Port;
            config.Username = settings.Username ?? "";
            config.LocalPort = settings.LocalPort > 0 ? settings.LocalPort : 18080;
            config.IgnoreRu = settings.IgnoreRu;
            if (settings.Routes != null)
                config.Routes = new Dictionary<string, string>(settings.Routes);
            try
            {
                config.Password = Dpapi.Unprotect(settings.PasswordEnc);
            }
            catch
            {
                config.Password = "";
            }
            return config;
        }

        public ProxySettings ToSettings()
        {
            ProxySettings settings = new ProxySettings();
            settings.Enabled = Enabled;
            settings.Type = Type;
            settings.Host = Host;
            settings.Port = Port;
            settings.Username = Username;
            settings.LocalPort = LocalPort;
            settings.IgnoreRu = IgnoreRu;
            if (Routes != null)
                settings.Routes = new Dictionary<string, string>(Routes);
            try
            {
                settings.PasswordEnc = Dpapi.Protect(Password);
            }
            catch (Exception ex)
            {
                settings.PasswordEnc = "";
                Log.Error("Не удалось зашифровать пароль прокси", ex);
            }
            return settings;
        }
    }
}
