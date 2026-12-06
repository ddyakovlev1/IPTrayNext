using System;
using System.Drawing;
using System.Threading;
using IPTray.Net;
using IPTray.System;
using IPTray.UI;

namespace IPTray
{
    public interface IPanelSink
    {
        void Render(AppState state);
    }

    public interface ITraySink
    {
        void SetIcon(Icon icon);
        void SetTooltip(string text);
    }

    public sealed class IpClientAdapter : IIpClient
    {
        public IpInfo Fetch(string proxyUrl)
        {
            return IpClient.Fetch(proxyUrl);
        }
    }

    public sealed class PingAdapter : IPingService
    {
        public double? Measure()
        {
            return Ping.Measure();
        }
    }

    public sealed class AppController : IDisposable
    {
        private readonly IIpClient _ip;
        private readonly IPingService _ping;
        private readonly IPanelSink _panel;
        private readonly ITraySink _tray;
        private readonly Func<string> _proxyUrl;
        private readonly object _gate = new object();
        private readonly AppState _state = new AppState
        {
            KillSwitchAvailable = true,
            TimezoneAvailable = true,
            AutostartAvailable = true
        };

        private int _ipGeneration;
        private int _pingGeneration;
        private NetworkWatcher _watcher;
        private bool _stopped;
        private string _trayKey = "";

        public AppController(IIpClient ip, IPingService ping, IPanelSink panel, ITraySink tray, Func<string> proxyUrl)
        {
            _ip = ip;
            _ping = ping;
            _panel = panel;
            _tray = tray;
            _proxyUrl = proxyUrl;
        }

        public AppState State
        {
            get { return _state; }
        }

        public event Action<IpInfo> IpUpdated;
        public event EventHandler NetworkChanged;

        public void Start()
        {
            if (_stopped)
                return;
            _watcher = new NetworkWatcher();
            _watcher.Changed += delegate { OnNetworkChanged(); };
            _watcher.Start();
            // The first launch loads IP, flag and ping once. Later refreshes are
            // user-driven, except for a proxy change (handled in AppContext).
            RefreshAll();
        }

        public void RefreshAll()
        {
            if (_stopped)
                return;
            int ipGeneration = Interlocked.Increment(ref _ipGeneration);
            int pingGeneration = Interlocked.Increment(ref _pingGeneration);
            _state.IpLoading = true;
            _state.PingLoading = true;
            _state.IpError = "";
            Render();
            StartIp(ipGeneration);
            StartPing(pingGeneration);
        }

        public void RefreshIpOnly()
        {
            if (_stopped)
                return;
            int generation = Interlocked.Increment(ref _ipGeneration);
            _state.IpLoading = true;
            _state.IpError = "";
            Render();
            StartIp(generation);
        }

        public void RefreshPing()
        {
            if (_stopped)
                return;
            int generation = Interlocked.Increment(ref _pingGeneration);
            _state.PingLoading = true;
            Render();
            StartPing(generation);
        }

        public void OnNetworkChanged()
        {
            EventHandler handler = NetworkChanged;
            if (handler != null)
                handler(this, EventArgs.Empty);
        }

        public bool WaitForIdle(int timeoutMs)
        {
            DateTime end = DateTime.UtcNow.AddMilliseconds(timeoutMs);
            while ((_state.IpLoading || _state.PingLoading) && DateTime.UtcNow < end)
                Thread.Sleep(10);
            return !_state.IpLoading && !_state.PingLoading;
        }

        private void StartIp(int generation)
        {
            Thread thread = new Thread(new ThreadStart(delegate { FetchIp(generation); }));
            thread.IsBackground = true;
            thread.Name = "iptray-ip";
            thread.Start();
        }

        private void StartPing(int generation)
        {
            Thread thread = new Thread(new ThreadStart(delegate { FetchPing(generation); }));
            thread.IsBackground = true;
            thread.Name = "iptray-ping";
            thread.Start();
        }

        private void FetchIp(int generation)
        {
            IpInfo info = null;
            string flag = null;
            Exception error = null;
            try
            {
                string proxy = _proxyUrl != null ? _proxyUrl() : null;
                info = _ip.Fetch(proxy);
                if (info == null)
                    throw new GeoException("Пустой ответ ipwho.is");
                flag = FlagCache.Fetch(info.CountryCode, AppPaths.Default.FlagsDir, proxy);
            }
            catch (Exception ex)
            {
                error = ex;
            }

            bool current;
            lock (_gate)
            {
                current = generation == _ipGeneration && !_stopped;
                if (current)
                {
                    if (error == null)
                    {
                        _state.Ip = info;
                        _state.FlagPath = flag ?? "";
                        _state.IpError = "";
                    }
                    else
                    {
                        _state.Ip = null;
                        _state.FlagPath = "";
                        _state.IpError = error.Message;
                    }
                    _state.IpLoading = false;
                }
            }

            if (!current)
                return;

            RefreshTrayIcon();
            Render();

            if (error == null && info != null)
            {
                Action<IpInfo> handler = IpUpdated;
                if (handler != null)
                    handler(info);
            }
        }

        private void FetchPing(int generation)
        {
            double? value = null;
            try
            {
                value = _ping.Measure();
            }
            catch
            {
                value = null;
            }

            bool current;
            lock (_gate)
            {
                current = generation == _pingGeneration && !_stopped;
                if (current)
                {
                    _state.Ping = value;
                    _state.PingLoading = false;
                }
            }

            if (current)
                Render();
        }

        public void RefreshTrayIcon()
        {
            bool proxyOff;
            bool timezoneOff;
            bool hasLocation;
            string flagPath;
            string ip;
            string key;

            lock (_gate)
            {
                proxyOff = !_state.ProxyEnabled;
                timezoneOff = !_state.TimezoneOn;
                hasLocation = _state.Ip != null && string.IsNullOrEmpty(_state.IpError);
                flagPath = _state.FlagPath ?? "";
                ip = hasLocation && _state.Ip.Ip != null ? _state.Ip.Ip : "";
                key = (proxyOff ? "1" : "0") +
                      (timezoneOff ? "1" : "0") + "|" +
                      (hasLocation ? "1" : "0") + "|" +
                      ip + "|" + flagPath;
                if (key == _trayKey)
                    return;
                _trayKey = key;
            }

            Icon icon;
            if (proxyOff || timezoneOff)
                icon = Theme.WarningIcon();
            else if (hasLocation)
                icon = FlagCache.LoadIcon(flagPath, 32, Tokens.Line) ?? Theme.AppIcon();
            else
                icon = Theme.AppIcon();

            _tray.SetIcon(icon);
            _tray.SetTooltip(BuildTooltip(ip, proxyOff, timezoneOff));
        }

        private static string BuildTooltip(string ip, bool proxyOff, bool timezoneOff)
        {
            // NotifyIcon.Text rejects strings longer than 63 characters.
            string warning;
            if (proxyOff && timezoneOff)
                warning = " · прокси и время выключены";
            else if (proxyOff)
                warning = " · прокси выключен";
            else if (timezoneOff)
                warning = " · время по прокси выключено";
            else
                warning = "";

            string text = "IP Tray Next";
            if (ip.Length > 0)
                text += " · " + ip;
            text += warning;
            if (text.Length > 63)
                text = "IP Tray Next" + warning;
            return text.Length > 63 ? text.Substring(0, 63) : text;
        }

        private void Render()
        {
            _panel.Render(_state);
        }

        public void Dispose()
        {
            if (_stopped)
                return;
            _stopped = true;
            Interlocked.Increment(ref _ipGeneration);
            Interlocked.Increment(ref _pingGeneration);
            if (_watcher != null)
            {
                _watcher.Stop();
                _watcher.Dispose();
                _watcher = null;
            }
        }
    }
}
