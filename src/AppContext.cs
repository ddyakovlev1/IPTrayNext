using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows.Forms;
using IPTray.Net;
using IPTray.Proxy;
using IPTray.Security;
using IPTray.System;
using IPTray.UI;

namespace IPTray
{
    public class AppContext : ApplicationContext
    {
        private readonly NotifyIcon _tray;
        private readonly Icon _trayIcon;
        private readonly AppSettings _settings;
        private readonly PanelForm _panel;
        private readonly AppController _controller;
        private readonly KillSwitch _killSwitch;
        private readonly ProxyBridge _proxyBridge;
        private readonly TimeZoneController _timezone;
        private readonly Autostart _autostart;
        private readonly SystemProxy _systemProxy;
        private readonly AppCoordinator _coordinator;
        private ProxyForm _proxyForm;
        private ConnectionsForm _connectionsForm;
        private TrayMenuForm _menu;
        private global::System.Windows.Forms.Timer _killTimer;
        private readonly object _gate = new object();
        private GeoList _geo;
        private DateTime _geoFetchedAt = DateTime.MinValue;
        private DateTime _lastPanelHide = DateTime.MinValue;

        public AppContext() : this(new AppSettings())
        {
        }

        public AppContext(AppSettings settings) : this(settings, false, false)
        {
        }

        public AppContext(AppSettings settings, bool showPanel) : this(settings, showPanel, false)
        {
        }

        public AppContext(AppSettings settings, bool showPanel, bool showProxy)
        {
            _settings = settings;
            _timezone = new TimeZoneController(
                settings.Timezone,
                SaveSettings,
                new TzUtil(),
                delegate { return DateTime.UtcNow; });

            _trayIcon = Theme.AppIcon();
            _tray = new NotifyIcon();
            _tray.Icon = _trayIcon;
            _tray.Text = "IP Tray Next";
            _tray.Visible = true;
            _tray.MouseClick += OnTrayClick;

            _panel = new PanelForm();
            _panel.VisibleChanged += delegate
            {
                if (!_panel.Visible)
                    _lastPanelHide = DateTime.Now;
            };
            _panel.RefreshAll += delegate { _controller.RefreshAll(); };
            _panel.ToggleKillSwitch += delegate { ToggleKillSwitch(); };
            _panel.ToggleProxy += delegate { ToggleProxy(); };
            _panel.ToggleTimezone += delegate { ToggleTimezone(); };
            _panel.OpenProxy += delegate { OpenProxyWindow(); };

            _controller = new AppController(
                new IpClientAdapter(),
                new PingAdapter(),
                _panel,
                new TraySink(_tray),
                delegate
                {
                    // IP, flag and timezone must show the address applications
                    // actually get through the local bridge.
                    return _proxyBridge != null && _proxyBridge.Running ? _proxyBridge.HttpUrl : null;
                });
            _controller.State.ProxyConfigured = settings.Proxy.Host.Length > 0 && settings.Proxy.Port > 0;
            _controller.State.LocalPort = settings.Proxy.LocalPort;
            _controller.State.KillSwitchAvailable = Admin.IsElevated();
            _controller.State.TimezoneAvailable = Admin.IsElevated();
            _controller.State.TimezoneOn = settings.Timezone.Enabled;
            _controller.State.ZoneReal = _timezone.RealIana() ?? "";
            _controller.IpUpdated += OnIpUpdated;
            _controller.NetworkChanged += delegate
            {
                _coordinator.OnNetworkChanged();
                if (_killSwitch.IsOn)
                    _killSwitch.Refresh();
                _controller.State.ProxyBlocked = _coordinator.ProxyBlocked;
                _controller.State.ProxyEnabled = _settings.Proxy.Enabled && _proxyBridge.Running;
                _controller.State.ProxyRunning = _proxyBridge.Running;
                _controller.State.ProxyError = _proxyBridge.LastError ?? "";
                _panel.Render(_controller.State);
                _controller.RefreshTrayIcon();
            };

            _autostart = new Autostart(new ProcessRunner(), "IPTrayNext", Application.ExecutablePath);
            _controller.State.AutostartAvailable = Admin.IsElevated();
            try { _controller.State.AutostartOn = _autostart.IsEnabled(); }
            catch { _controller.State.AutostartOn = false; }

            _killSwitch = new KillSwitch(
                new WfpEngine(),
                BuildKillSwitchPlan,
                Log.Error);
            _proxyBridge = new ProxyBridge();
            _proxyBridge.SetTunnelCheck(delegate
            {
                return !_killSwitch.IsOn || Adapters.TunnelLuid().HasValue;
            });
            _systemProxy = new SystemProxy(new RegistryStore());

            if (settings.KillSwitch && _controller.State.KillSwitchAvailable && !LegacyRunning())
            {
                if (!_killSwitch.Enable())
                    settings.KillSwitch = false;
            }
            else
            {
                settings.KillSwitch = false;
            }

            // The tunnel LUID changes when Happ reconnects; without a periodic
            // refresh the old permit stops matching and apps lose the network.
            _killTimer = new global::System.Windows.Forms.Timer();
            _killTimer.Interval = 5000;
            _killTimer.Tick += delegate { OnKillSwitchTick(); };
            _killTimer.Start();
            if (settings.Proxy.IgnoreRu || settings.Proxy.Enabled)
                RefreshGeo();

            if (LegacyOwnsSystemProxy())
            {
                settings.Proxy.Enabled = false;
                settings.SystemProxyOwned = false;
                Log.Error("Старая IP Tray управляет системным прокси; новая версия не будет его менять, пока старая запущена");
            }

            _coordinator = new AppCoordinator(
                settings,
                SaveSettings,
                new KillSwitchService(_killSwitch),
                new ProxyService(_proxyBridge),
                new SystemProxyService(_systemProxy, settings, SaveSettings),
                new TimeZoneService(_timezone),
                new AutostartService(_autostart),
                delegate { return Adapters.TunnelLuid().HasValue; });
            _coordinator.Start();

            _controller.State.KillSwitchOn = _killSwitch.IsOn;
            _controller.State.ProxyConfigured = settings.Proxy.Host.Length > 0 && settings.Proxy.Port > 0;
            _controller.State.LocalPort = settings.Proxy.LocalPort;
            _controller.State.ProxyEnabled = settings.Proxy.Enabled && _proxyBridge.Running;
            _controller.State.ProxyRunning = _proxyBridge.Running;
            _controller.State.ProxyError = _proxyBridge.LastError ?? "";
            _controller.State.ProxyBlocked = _coordinator.ProxyBlocked;
            _controller.State.TimezoneOn = settings.Timezone.Enabled;
            _controller.State.ZoneReal = _timezone.RealIana() ?? "";

            _controller.RefreshTrayIcon();
            _controller.Start();

            if (showProxy)
            {
                OpenProxyWindow();
            }
            else if (showPanel)
            {
                _panel.ShowPanel();
            }
        }

        private void OnTrayClick(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Right)
            {
                ShowMenu(Cursor.Position);
                return;
            }
            if (e.Button != MouseButtons.Left)
                return;

            if (_panel.Visible)
            {
                _panel.HidePanel();
                return;
            }
            if ((DateTime.Now - _lastPanelHide).TotalMilliseconds < 350)
                return;

            _panel.ShowPanel();
        }

        private void ShowMenu(Point point)
        {
            if (_menu != null)
            {
                _menu.Close();
                _menu.Dispose();
                _menu = null;
            }

            _menu = new TrayMenuForm(MenuModel.Build(_controller.State));
            _menu.Command += OnMenuCommand;
            _menu.FormClosed += delegate { _menu = null; };
            _menu.ShowAt(point);
        }

        private void OnMenuCommand(MenuAction action)
        {
            switch (action)
            {
                case MenuAction.Show:
                    if (!_panel.Visible)
                        _panel.ShowPanel();
                    break;
                case MenuAction.ToggleKillSwitch:
                    ToggleKillSwitch();
                    break;
                case MenuAction.ToggleProxy:
                    ToggleProxy();
                    break;
                case MenuAction.ToggleTimezone:
                    ToggleTimezone();
                    break;
                case MenuAction.ToggleAutostart:
                    ToggleAutostart();
                    break;
                case MenuAction.OpenProxy:
                    OpenProxyWindow();
                    break;
                case MenuAction.Exit:
                    ExitApplication();
                    break;
            }
        }

        private IReadOnlyList<WfpFilterSpec> BuildKillSwitchPlan()
        {
            List<string> apps = Adapters.HappPaths();
            string image = Adapters.CurrentImagePath();
            if (!string.IsNullOrEmpty(image) && !apps.Contains(image))
                apps.Add(image);
            ulong tunnel = Adapters.TunnelLuid() ?? 0;
            return WfpFilterPlan.Build(tunnel, Adapters.LoopbackLuid(), apps);
        }

        private void ToggleKillSwitch()
        {
            if (!_controller.State.KillSwitchAvailable)
                return;

            // Two kill switches at once fight over the same traffic: refuse to
            // enable while the old IP Tray is running.
            if (!_killSwitch.IsOn && LegacyRunning())
            {
                _controller.State.KillSwitchError = "Закройте старую IP Tray";
                Log.Error("Kill switch не включён: старая IP Tray запущена");
                _panel.Update(_controller.State);
                return;
            }
            _controller.State.KillSwitchError = "";

            bool on = _coordinator.ToggleKillSwitch();
            _controller.State.KillSwitchOn = on;
            _controller.State.ProxyEnabled = _settings.Proxy.Enabled && _proxyBridge.Running;
            _controller.State.ProxyRunning = _proxyBridge.Running;
            if (!string.IsNullOrEmpty(_proxyBridge.LastError))
                _controller.State.ProxyError = _proxyBridge.LastError;
            if (!string.IsNullOrEmpty(_killSwitch.LastError))
                Log.Error("Kill switch: " + _killSwitch.LastError);
            _panel.Update(_controller.State);
            _controller.RefreshTrayIcon();
        }

        private void OpenProxyWindow()
        {
            if (_proxyForm != null && !_proxyForm.IsDisposed)
            {
                _proxyForm.Activate();
                return;
            }

            ProxyConfig config = ProxyConfig.FromSettings(_settings.Proxy);
            _proxyForm = new ProxyForm(
                config,
                delegate { return _proxyBridge.Status(); },
                _settings.Timezone.Enabled);
            _proxyForm.SaveRequested += OnProxySave;
            _proxyForm.TestRequested += OnProxyTest;
            _proxyForm.TimezoneChanged += OnTimezoneChanged;
            _proxyForm.ConnectionsRequested += delegate { OpenConnectionsWindow(); };
            _proxyForm.ClosedEvent += delegate
            {
                CloseConnectionsWindow();
                _proxyForm = null;
            };
            _panel.HidePanel();
            _proxyForm.Show();
            _proxyForm.Activate();
        }

        private void OpenConnectionsWindow()
        {
            if (_proxyForm == null || _proxyForm.IsDisposed)
                return;
            if (_connectionsForm != null && !_connectionsForm.IsDisposed)
            {
                _connectionsForm.Activate();
                return;
            }
            _connectionsForm = new ConnectionsForm(
                delegate { return _proxyBridge.ConnectionsSnapshot(); },
                SetConnectionRoute,
                ResetConnectionRoute,
                ResetConnectionRoutes);
            _connectionsForm.FormClosed += delegate { _connectionsForm = null; };
            _connectionsForm.Show(_proxyForm);
        }

        private void CloseConnectionsWindow()
        {
            ConnectionsForm form = _connectionsForm;
            _connectionsForm = null;
            if (form == null || form.IsDisposed)
                return;
            form.Close();
            form.Dispose();
        }

        private void SetConnectionRoute(string host, ProxyRoute route)
        {
            string key = ProxyRoutes.NormalizeHost(host);
            if (key.Length == 0)
                return;
            _proxyBridge.SetRoute(key, route);
            _settings.Proxy.Routes[key] = ProxyRoutes.ToValue(route);
            SaveSettings();
        }

        private void ResetConnectionRoute(string host)
        {
            string key = ProxyRoutes.NormalizeHost(host);
            if (key.Length == 0)
                return;
            _proxyBridge.ResetRoute(key);
            _settings.Proxy.Routes.Remove(key);
            SaveSettings();
        }

        private void ResetConnectionRoutes()
        {
            _proxyBridge.ResetRoutes();
            _settings.Proxy.Routes.Clear();
            SaveSettings();
        }

        private void ToggleProxy()
        {
            if (!_controller.State.ProxyConfigured)
            {
                OpenProxyWindow();
                return;
            }
            ProxyConfig config = ProxyConfig.FromSettings(_settings.Proxy);
            OnProxySave(config, !_controller.State.ProxyEnabled);
        }

        private bool OnProxySave(ProxyConfig config, bool enabled)
        {
            config.Enabled = enabled;
            _controller.State.ProxyConfigured = config.IsConfigured();
            _controller.State.LocalPort = config.LocalPort;
            _controller.State.ProxyError = "";

            // Persist the edited fields first: with the switch off this is the
            // only thing "Сохранить" has to do, and it must never be discarded.
            bool saved = _coordinator.SaveProxyConfig(config, false);
            if (!saved)
            {
                _controller.State.ProxyError = "Укажите адрес и порт прокси";
                if (_proxyForm != null)
                    _proxyForm.ShowTestResult(false, _controller.State.ProxyError);
                _panel.Update(_controller.State);
                return false;
            }

            if (enabled)
            {
                if (LegacyOwnsSystemProxy())
                {
                    _coordinator.SaveProxyConfig(config, false);
                    _controller.State.ProxyEnabled = false;
                    _controller.State.ProxyRunning = false;
                    _controller.State.ProxyError = "Старая IP Tray управляет системным прокси. Закройте её.";
                    if (_proxyForm != null)
                    {
                        _proxyForm.ShowTestResult(false, _controller.State.ProxyError);
                        _proxyForm.SetEnabledState(false);
                    }
                    _panel.Update(_controller.State);
                    return false;
                }

                if (!_coordinator.SaveProxyConfig(config, true))
                {
                    _controller.State.ProxyEnabled = false;
                    _controller.State.ProxyRunning = false;
                    _controller.State.ProxyBlocked = _coordinator.ProxyBlocked;
                    _controller.State.ProxyError = _coordinator.ProxyBlocked
                        ? "Нет туннеля Happ"
                        : (!string.IsNullOrEmpty(_proxyBridge.LastError) ? _proxyBridge.LastError : "Не удалось включить прокси");
                    if (_proxyForm != null)
                    {
                        _proxyForm.ShowTestResult(false, _controller.State.ProxyError);
                        _proxyForm.SetEnabledState(false);
                    }
                    _panel.Update(_controller.State);
                    return false;
                }

                _controller.State.ProxyEnabled = true;
                _controller.State.ProxyRunning = true;
                _controller.State.ProxyBlocked = false;
                if (_proxyForm != null)
                    _proxyForm.ShowTestResult(true, "Мост запущен на 127.0.0.1:" + _proxyBridge.Port);
            }
            else
            {
                _controller.State.ProxyEnabled = false;
                _controller.State.ProxyRunning = false;
                _controller.State.ProxyBlocked = false;
                if (_proxyForm != null)
                    _proxyForm.ShowTestResult(true, "Мост выключен");
            }

            if (config.IgnoreRu && _geo == null)
                RefreshGeo();
            _controller.State.LocalPort = _settings.Proxy.LocalPort;
            _panel.Update(_controller.State);
            _controller.RefreshTrayIcon();
            // A proxy change changes the exit IP and flag: re-read both once,
            // even though background refreshes are otherwise off.
            _controller.RefreshAll();
            return true;
        }

        private void OnProxyTest(ProxyConfig config)
        {
            Thread thread = new Thread(new ThreadStart(delegate
            {
                UpstreamTestResult result = ProxyBridge.TestUpstream(config, 20000);
                ProxyForm form = _proxyForm;
                if (form != null && !form.IsDisposed)
                {
                    try
                    {
                        form.BeginInvoke(new Action(delegate
                        {
                            if (_proxyForm != null)
                                _proxyForm.ShowTestResult(result.Ok, result.Message);
                        }));
                    }
                    catch
                    {
                    }
                }
            }));
            thread.IsBackground = true;
            thread.Name = "iptray-proxy-test";
            thread.Start();
        }

        private void SaveSettings()
        {
            try
            {
                SettingsStore.Save(AppPaths.Default.SettingsPath, _settings);
            }
            catch (Exception ex)
            {
                Log.Error("Не удалось сохранить настройки", ex);
            }
        }

        private void OnIpUpdated(IpInfo info)
        {
            if (_panel.InvokeRequired)
            {
                try { _panel.BeginInvoke(new Action<IpInfo>(OnIpUpdated), info); }
                catch { }
                return;
            }
            try
            {
                _coordinator.OnIpUpdated(info);
            }
            catch (Exception ex)
            {
                Log.Error("Не удалось применить часовой пояс IP", ex);
            }
            _controller.State.ZoneReal = _timezone.RealIana() ?? "";
            _panel.Render(_controller.State);
        }

        private void ToggleAutostart()
        {
            if (!_controller.State.AutostartAvailable)
                return;
            _controller.State.AutostartOn = _coordinator.ToggleAutostart();
            _panel.Update(_controller.State);
        }

        private void ToggleTimezone()
        {
            if (!_controller.State.TimezoneAvailable)
                return;
            bool enabled = !_settings.Timezone.Enabled;
            _controller.State.TimezoneOn = _coordinator.SetTimezone(enabled);
            if (enabled && _controller.State.Ip != null)
                _coordinator.OnIpUpdated(_controller.State.Ip);
            _controller.State.ZoneReal = _timezone.RealIana() ?? "";
            _panel.Render(_controller.State);
            _controller.RefreshTrayIcon();
            if (_proxyForm != null)
                _proxyForm.SetTimezoneState(enabled);
        }

        private void OnTimezoneChanged(bool enabled)
        {
            if (!_controller.State.TimezoneAvailable)
            {
                if (_proxyForm != null)
                    _proxyForm.SetTimezoneState(false);
                return;
            }
            _controller.State.TimezoneOn = _coordinator.SetTimezone(enabled);
            if (enabled && _controller.State.Ip != null)
                _coordinator.OnIpUpdated(_controller.State.Ip);
            _controller.State.ZoneReal = _timezone.RealIana() ?? "";
            _panel.Render(_controller.State);
            _controller.RefreshTrayIcon();
        }

        private void OnKillSwitchTick()
        {
            if (!_killSwitch.IsOn)
                return;
            try { _killSwitch.Refresh(); }
            catch (Exception ex) { Log.Error("Не удалось пересобрать фильтры kill switch", ex); }
            if (_geo == null || DateTime.UtcNow - _geoFetchedAt > TimeSpan.FromHours(6))
                RefreshGeo();
        }

        private void RefreshGeo()
        {
            Thread thread = new Thread(new ThreadStart(delegate
            {
                try
                {
                    GeoList geo = GeoList.Download(new HttpGeoDownloader(), 15000);
                    if (geo.Size == 0)
                        geo = GeoList.Load(AppPaths.Default.GeoPath);
                    else
                        geo.Save(AppPaths.Default.GeoPath);
                    lock (_gate)
                    {
                        _geo = geo;
                        _geoFetchedAt = DateTime.UtcNow;
                    }
                    _proxyBridge.SetGeoList(geo);
                    Log.Error("Список RU-сетей загружен: " + geo.Size + " сетей");
                }
                catch (Exception ex)
                {
                    Log.Error("Не удалось загрузить список RU-сетей", ex);
                }
            }));
            thread.IsBackground = true;
            thread.Name = "iptray-geo";
            thread.Start();
        }

        private static bool LegacyRunning()
        {
            try
            {
                return global::System.Diagnostics.Process.GetProcessesByName("IPTray").Length > 0;
            }
            catch
            {
                return false;
            }
        }

        private bool LegacyOwnsSystemProxy()
        {
            try
            {
                string path = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "IPTray", "settings.json");
                if (!File.Exists(path))
                    return false;
                AppSettings legacy = SettingsStore.Load(path);
                return legacy.SystemProxyOwned;
            }
            catch
            {
                return false;
            }
        }

        private void ExitApplication()
        {
            if (_proxyForm != null && !_proxyForm.TryClose())
                return;
            CloseConnectionsWindow();
            _coordinator.Shutdown();
            if (_killTimer != null)
            {
                _killTimer.Dispose();
                _killTimer = null;
            }
            if (_proxyForm != null)
            {
                _proxyForm.Close();
                _proxyForm.Dispose();
                _proxyForm = null;
            }
            _controller.Dispose();
            _panel.Close();
            _panel.Dispose();
            _tray.Visible = false;
            _tray.Dispose();
            if (_menu != null)
            {
                _menu.Close();
                _menu.Dispose();
                _menu = null;
            }
            ExitThread();
        }

        protected override void ExitThreadCore()
        {
            CloseConnectionsWindow();
            if (_coordinator != null)
                _coordinator.Shutdown();
            if (_proxyForm != null)
            {
                _proxyForm.Close();
                _proxyForm.Dispose();
                _proxyForm = null;
            }
            if (_controller != null)
                _controller.Dispose();
            if (_panel != null)
            {
                _panel.Close();
                _panel.Dispose();
            }
            if (_tray != null)
            {
                _tray.Visible = false;
                _tray.Dispose();
            }
            if (_menu != null)
            {
                _menu.Close();
                _menu.Dispose();
                _menu = null;
            }
            base.ExitThreadCore();
        }

        private sealed class TraySink : ITraySink
        {
            private readonly NotifyIcon _tray;

            public TraySink(NotifyIcon tray)
            {
                _tray = tray;
            }

            public void SetIcon(Icon icon)
            {
                _tray.Icon = icon;
            }

            public void SetTooltip(string text)
            {
                _tray.Text = text;
            }
        }
    }
}
