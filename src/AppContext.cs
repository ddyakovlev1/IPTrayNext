using System;
using System.Collections.Generic;
using System.Drawing;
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
            try { _timezone.Recover(); }
            catch (Exception ex) { Log.Error("Не удалось восстановить часовой пояс", ex); }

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

            _autostart = new Autostart(new ProcessRunner(), "IPTrayNext", Application.ExecutablePath);
            _controller.State.AutostartAvailable = Admin.IsElevated();
            try { _controller.State.AutostartOn = _autostart.IsEnabled(); }
            catch { _controller.State.AutostartOn = false; }
            if (_controller.State.AutostartAvailable)
            {
                try { _autostart.RefreshPath(); }
                catch { }
            }

            _killSwitch = new KillSwitch(
                new WfpEngine(),
                BuildKillSwitchPlan,
                Log.Error);
            _proxyBridge = new ProxyBridge();

            if (settings.KillSwitch && _controller.State.KillSwitchAvailable)
            {
                if (_killSwitch.Enable())
                    _controller.State.KillSwitchOn = true;
                else
                    _controller.State.KillSwitchOn = false;
            }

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

            if (_killSwitch.IsOn)
                _killSwitch.Disable();
            else
                _killSwitch.Enable();

            _controller.State.KillSwitchOn = _killSwitch.IsOn;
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
            _settings.Proxy = config.ToSettings();
            _settings.Proxy.Enabled = enabled;
            SettingsStore.Save(AppPaths.Default.SettingsPath, _settings);

            _controller.State.ProxyConfigured = config.IsConfigured();
            _controller.State.LocalPort = config.LocalPort;
            _controller.State.ProxyError = "";

            if (enabled)
            {
                if (_proxyBridge.Running)
                    _proxyBridge.Stop();
                try
                {
                    _proxyBridge.Start(config);
                    _controller.State.ProxyEnabled = true;
                    _controller.State.ProxyRunning = true;
                    if (_proxyForm != null)
                        _proxyForm.ShowTestResult(true, "Мост запущен на 127.0.0.1:" + _proxyBridge.Port);
                }
                catch (Exception ex)
                {
                    _settings.Proxy.Enabled = false;
                    SettingsStore.Save(AppPaths.Default.SettingsPath, _settings);
                    _controller.State.ProxyEnabled = false;
                    _controller.State.ProxyRunning = false;
                    _controller.State.ProxyError = ex.Message;
                    if (_proxyForm != null)
                    {
                        _proxyForm.ShowTestResult(false, ex.Message);
                        _proxyForm.SetEnabledState(false);
                    }
                }
            }
            else
            {
                _proxyBridge.Stop();
                _controller.State.ProxyEnabled = false;
                _controller.State.ProxyRunning = false;
                if (_proxyForm != null)
                    _proxyForm.ShowTestResult(true, "Мост выключен");
            }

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
                _timezone.Apply(info.TimeZone);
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
            bool enabled = _autostart.IsEnabled();
            if (enabled)
                _autostart.Disable();
            else
                _autostart.Enable();
            _controller.State.AutostartOn = _autostart.IsEnabled();
            _panel.Update(_controller.State);
        }

        private void ToggleTimezone()
        {
            if (!_controller.State.TimezoneAvailable)
                return;
            bool enabled = !_settings.Timezone.Enabled;
            try
            {
                _timezone.SetEnabled(enabled);
            }
            catch (Exception ex)
            {
                Log.Error("Не удалось переключить часовой пояс", ex);
                return;
            }
            _controller.State.TimezoneOn = enabled;
            if (enabled && _controller.State.Ip != null)
                _timezone.Apply(_controller.State.Ip.TimeZone);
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
            try
            {
                _timezone.SetEnabled(enabled);
            }
            catch (Exception ex)
            {
                Log.Error("Не удалось переключить часовой пояс", ex);
                if (_proxyForm != null)
                    _proxyForm.SetTimezoneState(!enabled);
                return;
            }
            _controller.State.TimezoneOn = enabled;
            if (enabled && _controller.State.Ip != null)
                _timezone.Apply(_controller.State.Ip.TimeZone);
            _controller.State.ZoneReal = _timezone.RealIana() ?? "";
            _panel.Render(_controller.State);
        }

        private void ExitApplication()
        {
            _killSwitch.Disable();
            _timezone.Restore();
            _proxyBridge.Stop();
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
            if (_killSwitch != null)
                _killSwitch.Disable();
            if (_timezone != null)
                _timezone.Restore();
            if (_proxyBridge != null)
                _proxyBridge.Stop();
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
