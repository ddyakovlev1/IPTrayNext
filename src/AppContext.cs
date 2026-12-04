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
        private TrayMenuForm _menu;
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
            _panel.RefreshPing += delegate { _controller.RefreshPing(); };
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
                delegate { return null; });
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
                _controller.State.ProxyEnabled = _settings.Proxy.Enabled && _proxyBridge.Running;
                _controller.State.ProxyRunning = _proxyBridge.Running;
                _controller.State.ProxyError = _proxyBridge.LastError ?? "";
                _panel.Render(_controller.State);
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
            _controller.State.TimezoneOn = settings.Timezone.Enabled;
            _controller.State.ZoneReal = _timezone.RealIana() ?? "";

            _controller.Start();

            if (showProxy)
            {
                OpenProxyWindow();
            }
            else if (showPanel)
            {
                _controller.RefreshAll();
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

            _controller.RefreshAll();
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
                    {
                        _controller.RefreshAll();
                        _panel.ShowPanel();
                    }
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

            bool on = _coordinator.ToggleKillSwitch();
            _controller.State.KillSwitchOn = on;
            _controller.State.ProxyEnabled = _settings.Proxy.Enabled && _proxyBridge.Running;
            _controller.State.ProxyRunning = _proxyBridge.Running;
            if (!string.IsNullOrEmpty(_proxyBridge.LastError))
                _controller.State.ProxyError = _proxyBridge.LastError;
            if (!string.IsNullOrEmpty(_killSwitch.LastError))
                Log.Error("Kill switch: " + _killSwitch.LastError);
            _panel.Update(_controller.State);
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
            _proxyForm.ClosedEvent += delegate { _proxyForm = null; };
            _panel.HidePanel();
            _proxyForm.Show();
            _proxyForm.Activate();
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

        private void OnProxySave(ProxyConfig config, bool enabled)
        {
            config.Enabled = enabled;
            _controller.State.ProxyConfigured = config.IsConfigured();
            _controller.State.LocalPort = config.LocalPort;
            _controller.State.ProxyError = "";

            if (enabled)
            {
                if (LegacyOwnsSystemProxy())
                {
                    _controller.State.ProxyEnabled = false;
                    _controller.State.ProxyRunning = false;
                    _controller.State.ProxyError = "Старая IP Tray управляет системным прокси. Закройте её.";
                    if (_proxyForm != null)
                    {
                        _proxyForm.ShowTestResult(false, _controller.State.ProxyError);
                        _proxyForm.SetEnabledState(false);
                    }
                    _panel.Update(_controller.State);
                    return;
                }

                if (!_coordinator.StartProxy(config))
                {
                    _controller.State.ProxyEnabled = false;
                    _controller.State.ProxyRunning = false;
                    _controller.State.ProxyError = !string.IsNullOrEmpty(_proxyBridge.LastError)
                        ? _proxyBridge.LastError
                        : "Не удалось включить прокси";
                    if (_proxyForm != null)
                    {
                        _proxyForm.ShowTestResult(false, _controller.State.ProxyError);
                        _proxyForm.SetEnabledState(false);
                    }
                }
                else
                {
                    _controller.State.ProxyEnabled = true;
                    _controller.State.ProxyRunning = true;
                    if (_proxyForm != null)
                        _proxyForm.ShowTestResult(true, "Мост запущен на 127.0.0.1:" + _proxyBridge.Port);
                }
            }
            else
            {
                _coordinator.StopProxy();
                _controller.State.ProxyEnabled = false;
                _controller.State.ProxyRunning = false;
                if (_proxyForm != null)
                    _proxyForm.ShowTestResult(true, "Мост выключен");
            }

            _controller.State.LocalPort = _settings.Proxy.LocalPort;
            _panel.Update(_controller.State);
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
            SettingsStore.Save(AppPaths.Default.SettingsPath, _settings);
        }

        private void OnIpUpdated(IpInfo info)
        {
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
            _coordinator.Shutdown();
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
