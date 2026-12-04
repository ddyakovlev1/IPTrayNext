using System;
using System.Drawing;
using System.Windows.Forms;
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
        private TrayMenuForm _menu;
        private DateTime _lastPanelHide = DateTime.MinValue;

        public AppContext() : this(new AppSettings())
        {
        }

        public AppContext(AppSettings settings) : this(settings, false)
        {
        }

        public AppContext(AppSettings settings, bool showPanel)
        {
            _settings = settings;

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
            _panel.ToggleKillSwitch += delegate { };
            _panel.ToggleProxy += delegate { };
            _panel.ToggleTimezone += delegate { };
            _panel.OpenProxy += delegate { };

            _controller = new AppController(
                new IpClientAdapter(),
                new PingAdapter(),
                _panel,
                new TraySink(_tray),
                delegate { return null; });
            _controller.State.ProxyConfigured = settings.Proxy.Host.Length > 0 && settings.Proxy.Port > 0;
            _controller.State.LocalPort = settings.Proxy.LocalPort;
            _controller.Start();

            if (showPanel)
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
                case MenuAction.Exit:
                    ExitApplication();
                    break;
            }
        }

        private void ExitApplication()
        {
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
