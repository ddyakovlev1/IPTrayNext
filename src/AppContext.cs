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
        private readonly AppState _state;
        private readonly AppSettings _settings;
        private TrayMenuForm _menu;

        public AppContext() : this(new AppSettings())
        {
        }

        public AppContext(AppSettings settings)
        {
            _settings = settings;

            _state = new AppState
            {
                KillSwitchAvailable = true,
                TimezoneAvailable = true,
                AutostartAvailable = true,
                ProxyConfigured = settings.Proxy.Host.Length > 0 && settings.Proxy.Port > 0,
                LocalPort = settings.Proxy.LocalPort
            };

            _trayIcon = Theme.AppIcon();
            _tray = new NotifyIcon();
            _tray.Icon = _trayIcon;
            _tray.Text = "IP Tray Next";
            _tray.Visible = true;
            _tray.MouseClick += OnTrayClick;
        }

        private void OnTrayClick(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Right)
                ShowMenu(Cursor.Position);
        }

        private void ShowMenu(Point point)
        {
            if (_menu != null)
            {
                _menu.Close();
                _menu.Dispose();
                _menu = null;
            }

            _menu = new TrayMenuForm(MenuModel.Build(_state));
            _menu.Command += OnMenuCommand;
            _menu.FormClosed += delegate { _menu = null; };
            _menu.ShowAt(point);
        }

        private void OnMenuCommand(MenuAction action)
        {
            switch (action)
            {
                case MenuAction.Exit:
                    ExitApplication();
                    break;
            }
        }

        private void ExitApplication()
        {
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
    }
}
