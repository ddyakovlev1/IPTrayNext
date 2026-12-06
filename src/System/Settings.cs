using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;
using IPTray.Proxy;

namespace IPTray.System
{
    public sealed class ProxySettings
    {
        public bool Enabled;
        public string Type = "socks5";
        public string Host = "";
        public int Port;
        public string Username = "";
        public string PasswordEnc = "";
        public int LocalPort = 18080;
        public bool IgnoreRu;
        public Dictionary<string, string> Routes = new Dictionary<string, string>();
    }

    public sealed class TimeZoneSettings
    {
        public bool Enabled;
        public string Backup = "";
        public string BackupIana = "";
        public string Applied = "";
        public bool Owned;
    }

    public sealed class SystemProxyBackup
    {
        public int ProxyEnable;
        public string ProxyServer = "";
        public string ProxyOverride = "";
        public string AutoConfigUrl;
    }

    public sealed class AppSettings
    {
        public bool KillSwitch;
        public ProxySettings Proxy = new ProxySettings();
        public TimeZoneSettings Timezone = new TimeZoneSettings();
        public SystemProxyBackup SystemProxyBackup = new SystemProxyBackup();
        public bool SystemProxyOwned;

        public AppSettings Clone()
        {
            AppSettings copy = new AppSettings();
            copy.KillSwitch = KillSwitch;
            copy.Proxy.Enabled = Proxy.Enabled;
            copy.Proxy.Type = Proxy.Type;
            copy.Proxy.Host = Proxy.Host;
            copy.Proxy.Port = Proxy.Port;
            copy.Proxy.Username = Proxy.Username;
            copy.Proxy.PasswordEnc = Proxy.PasswordEnc;
            copy.Proxy.LocalPort = Proxy.LocalPort;
            copy.Proxy.IgnoreRu = Proxy.IgnoreRu;
            copy.Proxy.Routes = new Dictionary<string, string>(Proxy.Routes);
            copy.Timezone.Enabled = Timezone.Enabled;
            copy.Timezone.Backup = Timezone.Backup;
            copy.Timezone.BackupIana = Timezone.BackupIana;
            copy.Timezone.Applied = Timezone.Applied;
            copy.Timezone.Owned = Timezone.Owned;
            copy.SystemProxyBackup.ProxyEnable = SystemProxyBackup.ProxyEnable;
            copy.SystemProxyBackup.ProxyServer = SystemProxyBackup.ProxyServer;
            copy.SystemProxyBackup.ProxyOverride = SystemProxyBackup.ProxyOverride;
            copy.SystemProxyBackup.AutoConfigUrl = SystemProxyBackup.AutoConfigUrl;
            copy.SystemProxyOwned = SystemProxyOwned;
            return copy;
        }
    }

    public static class SettingsStore
    {
        public static string LastError = "";

        private static readonly JavaScriptSerializer Json = new JavaScriptSerializer();
        private static readonly object Gate = new object();

        public static AppSettings Load(string path)
        {
            LastError = "";
            if (!File.Exists(path))
                return new AppSettings();

            try
            {
                Dictionary<string, object> root = Json.DeserializeObject(File.ReadAllText(path, Encoding.UTF8)) as Dictionary<string, object>;
                if (root == null)
                    throw new FormatException("Корень настроек должен быть объектом");

                AppSettings settings = new AppSettings();
                settings.KillSwitch = GetBool(root, false, "kill_switch", "KillSwitch");

                Dictionary<string, object> proxy = GetDict(root, "proxy", "Proxy");
                if (proxy != null)
                {
                    settings.Proxy.Enabled = GetBool(proxy, false, "enabled", "Enabled");
                    settings.Proxy.Type = GetString(proxy, "socks5", "type", "Type");
                    settings.Proxy.Host = GetString(proxy, "", "host", "Host");
                    settings.Proxy.Port = GetInt(proxy, 0, "port", "Port");
                    settings.Proxy.Username = GetString(proxy, "", "username", "Username");
                    settings.Proxy.PasswordEnc = GetString(proxy, "", "password_enc", "PasswordEnc");
                    int localPort = GetInt(proxy, 18080, "local_port", "LocalPort");
                    settings.Proxy.LocalPort = localPort > 0 ? localPort : 18080;
                    settings.Proxy.IgnoreRu = GetBool(proxy, false, "ignore_ru", "IgnoreRu");
                    ReadRoutes(proxy, settings.Proxy.Routes);
                }

                Dictionary<string, object> timezone = GetDict(root, "timezone", "Timezone");
                if (timezone != null)
                {
                    settings.Timezone.Enabled = GetBool(timezone, false, "enabled", "Enabled");
                    settings.Timezone.Backup = GetString(timezone, "", "backup", "Backup");
                    settings.Timezone.BackupIana = GetString(timezone, "", "backup_iana", "BackupIana");
                    settings.Timezone.Applied = GetString(timezone, "", "applied", "Applied");
                    settings.Timezone.Owned = GetBool(timezone, false, "owned", "Owned");
                }

                Dictionary<string, object> backup = GetDict(root, "system_proxy_backup", "SystemProxyBackup");
                if (backup != null)
                {
                    settings.SystemProxyBackup.ProxyEnable = GetInt(backup, 0, "ProxyEnable", "proxy_enable");
                    settings.SystemProxyBackup.ProxyServer = GetString(backup, "", "ProxyServer", "proxy_server");
                    settings.SystemProxyBackup.ProxyOverride = GetString(backup, "", "ProxyOverride", "proxy_override");
                    object autoConfig = GetValue(backup, "AutoConfigURL", "AutoConfigUrl", "auto_config_url");
                    settings.SystemProxyBackup.AutoConfigUrl = autoConfig as string;
                }

                settings.SystemProxyOwned = GetBool(root, false, "system_proxy_owned", "SystemProxyOwned");
                return settings;
            }
            catch (Exception ex)
            {
                LastError = ex.Message;
                return new AppSettings();
            }
        }

        public static void Save(string path, AppSettings settings)
        {
            lock (Gate)
            {
                SaveCore(path, settings);
            }
        }

        private static void SaveCore(string path, AppSettings settings)
        {
            Dictionary<string, object> proxy = new Dictionary<string, object>();
            proxy["enabled"] = settings.Proxy.Enabled;
            proxy["type"] = settings.Proxy.Type ?? "socks5";
            proxy["host"] = settings.Proxy.Host ?? "";
            proxy["port"] = settings.Proxy.Port;
            proxy["username"] = settings.Proxy.Username ?? "";
            proxy["password_enc"] = settings.Proxy.PasswordEnc ?? "";
            proxy["local_port"] = settings.Proxy.LocalPort;
            proxy["ignore_ru"] = settings.Proxy.IgnoreRu;
            proxy["routes"] = WriteRoutes(settings.Proxy.Routes);

            Dictionary<string, object> timezone = new Dictionary<string, object>();
            timezone["enabled"] = settings.Timezone.Enabled;
            timezone["backup"] = settings.Timezone.Backup ?? "";
            timezone["backup_iana"] = settings.Timezone.BackupIana ?? "";
            timezone["applied"] = settings.Timezone.Applied ?? "";
            timezone["owned"] = settings.Timezone.Owned;

            Dictionary<string, object> backup = new Dictionary<string, object>();
            backup["ProxyEnable"] = settings.SystemProxyBackup.ProxyEnable;
            backup["ProxyServer"] = settings.SystemProxyBackup.ProxyServer ?? "";
            backup["ProxyOverride"] = settings.SystemProxyBackup.ProxyOverride ?? "";
            backup["AutoConfigURL"] = settings.SystemProxyBackup.AutoConfigUrl;

            Dictionary<string, object> root = new Dictionary<string, object>();
            root["kill_switch"] = settings.KillSwitch;
            root["proxy"] = proxy;
            root["timezone"] = timezone;
            root["system_proxy_backup"] = backup;
            root["system_proxy_owned"] = settings.SystemProxyOwned;

            string text = Json.Serialize(root);
            string directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory))
                Directory.CreateDirectory(directory);
            string temp = path + ".tmp";
            File.WriteAllText(temp, text, new UTF8Encoding(false));
            if (File.Exists(path))
                File.Replace(temp, path, null);
            else
                File.Move(temp, path);
        }

        public static AppSettings ImportLegacy(string oldPath)
        {
            AppSettings settings = Load(oldPath);
            settings.KillSwitch = false;
            settings.Proxy.Enabled = false;
            settings.Timezone.Enabled = false;
            settings.Timezone.Backup = "";
            settings.Timezone.BackupIana = "";
            settings.Timezone.Applied = "";
            settings.Timezone.Owned = false;
            settings.SystemProxyOwned = false;
            return settings;
        }

        private static void ReadRoutes(Dictionary<string, object> proxy, Dictionary<string, string> routes)
        {
            Dictionary<string, object> stored = GetDict(proxy, "routes", "Routes");
            if (stored == null)
                return;
            foreach (KeyValuePair<string, object> pair in stored)
            {
                string host = ProxyRoutes.NormalizeHost(pair.Key);
                if (host.Length == 0)
                    continue;
                ProxyRoute route;
                if (ProxyRoutes.TryParse(Convert.ToString(pair.Value), out route))
                    routes[host] = ProxyRoutes.ToValue(route);
            }
        }

        private static Dictionary<string, object> WriteRoutes(Dictionary<string, string> routes)
        {
            Dictionary<string, object> stored = new Dictionary<string, object>();
            if (routes == null)
                return stored;
            foreach (KeyValuePair<string, string> pair in routes)
            {
                string host = ProxyRoutes.NormalizeHost(pair.Key);
                if (host.Length == 0)
                    continue;
                ProxyRoute route;
                if (ProxyRoutes.TryParse(pair.Value, out route))
                    stored[host] = ProxyRoutes.ToValue(route);
            }
            return stored;
        }

        private static object GetValue(Dictionary<string, object> dict, params string[] names)
        {
            for (int i = 0; i < names.Length; i++)
            {
                object value;
                if (dict.TryGetValue(names[i], out value))
                    return value;
            }
            return null;
        }

        private static Dictionary<string, object> GetDict(Dictionary<string, object> dict, params string[] names)
        {
            return GetValue(dict, names) as Dictionary<string, object>;
        }

        private static string GetString(Dictionary<string, object> dict, string fallback, params string[] names)
        {
            object value = GetValue(dict, names);
            return value == null ? fallback : Convert.ToString(value);
        }

        private static int GetInt(Dictionary<string, object> dict, int fallback, params string[] names)
        {
            object value = GetValue(dict, names);
            if (value == null)
                return fallback;
            try
            {
                return Convert.ToInt32(value);
            }
            catch
            {
                return fallback;
            }
        }

        private static bool GetBool(Dictionary<string, object> dict, bool fallback, params string[] names)
        {
            object value = GetValue(dict, names);
            if (value == null)
                return fallback;
            if (value is bool)
                return (bool)value;
            string text = Convert.ToString(value);
            return string.Equals(text, "true", StringComparison.OrdinalIgnoreCase) || text == "1";
        }
    }
}
