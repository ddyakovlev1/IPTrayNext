using System;
using System.Collections.Generic;
using System.Linq;
using IPTray.Proxy;

namespace IPTray.UI
{
    public sealed class ProxyFormModel
    {
        private ProxyConfig _initial;
        private bool _initialTimezone;

        public bool Enabled;
        public string Type = "socks5";
        public string Host = "";
        public string PortText = "";
        public string Username = "";
        public string Password = "";
        public string LocalPortText = "18080";
        public bool IgnoreRu;
        public bool TimezoneEnabled = true;

        public ProxyFormModel(ProxyConfig config)
            : this(config, true)
        {
        }

        public ProxyFormModel(ProxyConfig config, bool timezoneEnabled)
        {
            _initial = Clone(config ?? new ProxyConfig());
            _initialTimezone = timezoneEnabled;
            Enabled = _initial.Enabled;
            Type = _initial.Type;
            Host = _initial.Host;
            PortText = _initial.Port > 0 ? _initial.Port.ToString() : "";
            Username = _initial.Username;
            Password = _initial.Password;
            LocalPortText = _initial.LocalPort > 0 ? _initial.LocalPort.ToString() : "18080";
            IgnoreRu = _initial.IgnoreRu;
            TimezoneEnabled = timezoneEnabled;
        }

        public ProxyConfig Current
        {
            get { return Gather(); }
        }

        public string[] Errors
        {
            get { return Gather().Validate().ToArray(); }
        }

        public bool Dirty
        {
            get
            {
                ProxyConfig current = Gather();
                return current.Enabled != _initial.Enabled ||
                       current.Type != _initial.Type ||
                       current.Host != _initial.Host ||
                       current.Port != _initial.Port ||
                       current.Username != _initial.Username ||
                       current.Password != _initial.Password ||
                       current.LocalPort != _initial.LocalPort ||
                       current.IgnoreRu != _initial.IgnoreRu ||
                       TimezoneEnabled != _initialTimezone;
            }
        }

        public bool CanSave
        {
            get { return Dirty && Errors.Length == 0; }
        }

        public void SetField(string name, string value)
        {
            switch (name)
            {
                case "enabled":
                    Enabled = value == "true" || value == "1";
                    break;
                case "type":
                    Type = value ?? "socks5";
                    break;
                case "host":
                    Host = value ?? "";
                    break;
                case "port":
                    PortText = value ?? "";
                    break;
                case "username":
                    Username = value ?? "";
                    break;
                case "password":
                    Password = value ?? "";
                    break;
                case "localPort":
                    LocalPortText = value ?? "";
                    break;
                case "ignoreRu":
                    IgnoreRu = value == "true" || value == "1";
                    break;
                case "timezone":
                    TimezoneEnabled = value == "true" || value == "1";
                    break;
            }
        }

        public bool TryBuild(out ProxyConfig config, out string error)
        {
            config = Gather();
            List<string> errors = config.Validate();
            if (errors.Count > 0)
            {
                error = errors[0];
                return false;
            }
            error = "";
            return true;
        }

        public void MarkSaved()
        {
            _initial = Clone(Gather());
            _initialTimezone = TimezoneEnabled;
        }

        private ProxyConfig Gather()
        {
            ProxyConfig config = new ProxyConfig();
            config.Enabled = Enabled;
            config.Type = Type;
            config.Host = (Host ?? "").Trim();
            int port;
            config.Port = int.TryParse((PortText ?? "").Trim(), out port) ? port : 0;
            config.Username = Username ?? "";
            config.Password = Password ?? "";
            int localPort;
            config.LocalPort = int.TryParse((LocalPortText ?? "").Trim(), out localPort) ? localPort : 0;
            config.IgnoreRu = IgnoreRu;
            return config;
        }

        private static ProxyConfig Clone(ProxyConfig source)
        {
            ProxyConfig config = new ProxyConfig();
            config.Enabled = source.Enabled;
            config.Type = source.Type;
            config.Host = source.Host;
            config.Port = source.Port;
            config.Username = source.Username;
            config.Password = source.Password;
            config.LocalPort = source.LocalPort;
            config.IgnoreRu = source.IgnoreRu;
            return config;
        }
    }
}
