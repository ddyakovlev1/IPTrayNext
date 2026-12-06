using System;
using System.Collections.Generic;
using IPTray.Net;
using IPTray.Proxy;
using IPTray.Security;
using IPTray.System;

namespace IPTray
{
    public interface IKillSwitchService
    {
        bool IsOn { get; }
        bool Available { get; }
        string LastError { get; }
        bool Enable();
        void Disable();
        void Refresh();
    }

    public interface IProxyService
    {
        bool Running { get; }
        bool Start(ProxyConfig config);
        void Stop();
        ProxyStatus Status();
    }

    public interface ISystemProxyService
    {
        bool Apply(int port);
        void Restore();
        void Recover();
        SystemProxyBackup Backup { get; }
        bool Owned { get; }
    }

    public interface ITimeZoneService
    {
        bool Enabled { get; }
        void SetEnabled(bool enabled);
        void Recover();
        void Apply(string iana);
        void Restore();
    }

    public interface IAutostartService
    {
        bool IsEnabled();
        bool Enable();
        bool Disable();
        void RefreshPath();
    }

    public sealed class KillSwitchService : IKillSwitchService
    {
        private readonly KillSwitch _killSwitch;

        public KillSwitchService(KillSwitch killSwitch)
        {
            _killSwitch = killSwitch;
        }

        public bool IsOn { get { return _killSwitch.IsOn; } }
        public bool Available { get { return Admin.IsElevated(); } }
        public string LastError { get { return _killSwitch.LastError; } }
        public bool Enable() { return _killSwitch.Enable(); }
        public void Disable() { _killSwitch.Disable(); }
        public void Refresh() { _killSwitch.Refresh(); }
    }

    public sealed class ProxyService : IProxyService
    {
        private readonly ProxyBridge _bridge;

        public ProxyService(ProxyBridge bridge)
        {
            _bridge = bridge;
        }

        public bool Running { get { return _bridge.Running; } }

        public bool Start(ProxyConfig config)
        {
            try
            {
                _bridge.Start(config);
                return true;
            }
            catch
            {
                return false;
            }
        }

        public void Stop()
        {
            _bridge.Stop();
        }

        public ProxyStatus Status()
        {
            return _bridge.Status();
        }
    }

    public sealed class SystemProxyService : ISystemProxyService
    {
        private readonly SystemProxy _proxy;
        private readonly AppSettings _settings;
        private readonly Action _save;

        public SystemProxyService(SystemProxy proxy, AppSettings settings, Action save)
        {
            _proxy = proxy;
            _settings = settings;
            _save = save;
        }

        public SystemProxyBackup Backup { get { return _proxy.Backup; } }
        public bool Owned { get { return _proxy.Owned; } }

        public bool Apply(int port)
        {
            if (!_proxy.Apply(port))
                return false;
            _settings.SystemProxyBackup = _proxy.Backup;
            _settings.SystemProxyOwned = _proxy.Owned;
            _save();
            return true;
        }

        public void Restore()
        {
            _proxy.Restore();
            _settings.SystemProxyBackup = new SystemProxyBackup();
            _settings.SystemProxyOwned = false;
            _save();
        }

        public void Recover()
        {
            if (!_settings.SystemProxyOwned)
                return;
            _proxy.Owned = true;
            _proxy.Backup = _settings.SystemProxyBackup;
            _proxy.Recover();
            _settings.SystemProxyBackup = new SystemProxyBackup();
            _settings.SystemProxyOwned = false;
            _save();
        }
    }

    public sealed class TimeZoneService : ITimeZoneService
    {
        private readonly TimeZoneController _controller;

        public TimeZoneService(TimeZoneController controller)
        {
            _controller = controller;
        }

        public bool Enabled { get { return _controller.Enabled; } }
        public void SetEnabled(bool enabled) { _controller.SetEnabled(enabled); }
        public void Recover() { _controller.Recover(); }
        public void Apply(string iana) { _controller.Apply(iana); }
        public void Restore() { _controller.Restore(); }
    }

    public sealed class AutostartService : IAutostartService
    {
        private readonly Autostart _autostart;

        public AutostartService(Autostart autostart)
        {
            _autostart = autostart;
        }

        public bool IsEnabled() { return _autostart.IsEnabled(); }
        public bool Enable() { return _autostart.Enable(); }
        public bool Disable() { return _autostart.Disable(); }
        public void RefreshPath() { _autostart.RefreshPath(); }
    }

    public sealed class AppCoordinator
    {
        private readonly AppSettings _settings;
        private readonly Action _save;
        private readonly IKillSwitchService _killSwitch;
        private readonly IProxyService _proxy;
        private readonly ISystemProxyService _systemProxy;
        private readonly ITimeZoneService _timezone;
        private readonly IAutostartService _autostart;
        private readonly Func<bool> _hasTunnel;
        private bool _started;
        private bool _shutdown;
        private bool _proxyWanted;

        public AppCoordinator(
            AppSettings settings,
            Action save,
            IKillSwitchService killSwitch,
            IProxyService proxy,
            ISystemProxyService systemProxy,
            ITimeZoneService timezone,
            IAutostartService autostart,
            Func<bool> hasTunnel)
        {
            _settings = settings;
            _save = save;
            _killSwitch = killSwitch;
            _proxy = proxy;
            _systemProxy = systemProxy;
            _timezone = timezone;
            _autostart = autostart;
            _hasTunnel = hasTunnel;
        }

        public AppSettings Settings { get { return _settings; } }
        public bool ProxyEnabled { get { return _settings.Proxy.Enabled; } }
        public bool ProxyRunning { get { return _proxy.Running; } }
        public bool ProxyBlocked { get; private set; }
        public bool KillSwitchOn { get { return _killSwitch.IsOn; } }

        public void Start()
        {
            if (_started)
                return;
            _started = true;

            _timezone.Recover();
            _systemProxy.Recover();

            if (_settings.KillSwitch && _killSwitch.Available)
            {
                if (!_killSwitch.Enable())
                    _settings.KillSwitch = false;
            }
            else
            {
                _settings.KillSwitch = false;
            }

            if (_settings.Proxy.Enabled && _settings.Proxy.Host.Length > 0)
            {
                if (!StartProxy(ProxyConfig.FromSettings(_settings.Proxy)))
                    _settings.Proxy.Enabled = false;
            }

            try { _autostart.RefreshPath(); }
            catch { }
            _save();
        }

        public void Shutdown()
        {
            if (_shutdown)
                return;
            _shutdown = true;
            StopProxy();
            _timezone.Restore();
            _killSwitch.Disable();
            _settings.KillSwitch = false;
            _save();
        }

        public bool StartProxy()
        {
            return StartProxy(ProxyConfig.FromSettings(_settings.Proxy));
        }

        public bool StartProxy(ProxyConfig config)
        {
            if (config == null || !config.IsConfigured())
                return false;
            _proxyWanted = true;
            if (_proxy.Running)
                StopProxyInternal(true);
            if (_killSwitch.IsOn && _hasTunnel != null && !_hasTunnel())
            {
                ProxyBlocked = true;
                SaveConfig(config, true);
                return false;
            }

            SaveConfig(config, true);
            if (!_proxy.Start(config))
            {
                ProxyBlocked = false;
                SaveConfig(config, false);
                return false;
            }

            ProxyStatus status = _proxy.Status();
            if (!_systemProxy.Apply(status.LocalPort))
            {
                _proxy.Stop();
                ProxyBlocked = false;
                SaveConfig(config, false);
                return false;
            }

            _settings.SystemProxyBackup = _systemProxy.Backup;
            _settings.SystemProxyOwned = _systemProxy.Owned;
            ProxyBlocked = false;
            _save();
            return true;
        }

        // Persists edited fields even when the bridge is off or failed to start,
        // so "Сохранить" never silently discards the form.
        public bool SaveProxyConfig(ProxyConfig config, bool enabled)
        {
            if (config == null || !config.IsConfigured())
                return false;
            if (!enabled)
            {
                _proxyWanted = false;
                ProxyBlocked = false;
                StopProxyInternal(false);
                SaveConfig(config, false);
                return true;
            }
            return StartProxy(config);
        }

        private void SaveConfig(ProxyConfig config, bool enabled)
        {
            Dictionary<string, string> routes = _settings.Proxy.Routes;
            _settings.Proxy = config.ToSettings();
            _settings.Proxy.Routes = routes ?? new Dictionary<string, string>();
            _settings.Proxy.Enabled = enabled;
            // ProxyFormModel.Gather() never edits routes, so the config passed to
            // StartProxy would otherwise carry an empty or stale map.
            config.Routes = new Dictionary<string, string>(_settings.Proxy.Routes);
            _save();
        }

        public void StopProxy()
        {
            _proxyWanted = false;
            StopProxyInternal(false);
        }

        private void StopProxyInternal(bool keepWanted)
        {
            _proxyWanted = keepWanted;
            _systemProxy.Restore();
            _proxy.Stop();
            _settings.Proxy.Enabled = keepWanted;
            _settings.SystemProxyOwned = false;
            _settings.SystemProxyBackup = new SystemProxyBackup();
            _save();
        }

        public void OnNetworkChanged()
        {
            bool tunnel = _hasTunnel == null || _hasTunnel();
            if (_killSwitch.IsOn && !tunnel)
            {
                ProxyBlocked = true;
                if (_proxyWanted && _proxy.Running)
                    StopProxyInternal(true);
                return;
            }
            ProxyBlocked = false;
            if (!_proxyWanted)
                return;
            if (!_proxy.Running)
                StartProxy(ProxyConfig.FromSettings(_settings.Proxy));
        }

        public bool ToggleKillSwitch()
        {
            if (!_killSwitch.Available)
                return false;
            if (_killSwitch.IsOn)
                _killSwitch.Disable();
            else
                _killSwitch.Enable();

            _settings.KillSwitch = _killSwitch.IsOn;
            if (_killSwitch.IsOn && _hasTunnel != null && !_hasTunnel())
            {
                ProxyBlocked = _proxyWanted;
                if (_proxy.Running)
                    StopProxyInternal(true);
            }
            else
            {
                ProxyBlocked = false;
            }
            _save();
            return _killSwitch.IsOn;
        }

        public bool SetTimezone(bool enabled)
        {
            _timezone.SetEnabled(enabled);
            return _timezone.Enabled;
        }

        public bool ToggleAutostart()
        {
            if (_autostart.IsEnabled())
                _autostart.Disable();
            else
                _autostart.Enable();
            return _autostart.IsEnabled();
        }

        public void OnIpUpdated(IpInfo info)
        {
            if (info != null)
                _timezone.Apply(info.TimeZone);
        }
    }
}
