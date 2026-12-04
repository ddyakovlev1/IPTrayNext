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
        private int _retryDelay = 30;
        private NetworkWatcher _watcher;
        private Timer _ipTimer;
        private Timer _retryTimer;
        private bool _stopped;

        public AppController(IIpClient ip, IPingService ping, IPanelSink panel, ITraySink tray, Func<string> proxyUrl)
        {
            _ip = ip;
            _ping = ping;
            _panel = panel;
            _tray = tray;
            _proxyUrl = proxyUrl;
            _retryTimer = new Timer(OnRetry, null, Timeout.Infinite, Timeout.Infinite);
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
            _ipTimer = new Timer(delegate { RefreshIpOnly(); }, null, 600000, 600000);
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
            RefreshAll();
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
                        ResetRetry();
                    }
                    else
                    {
                        _state.Ip = null;
                        _state.FlagPath = "";
                        _state.IpError = error.Message;
                        ScheduleRetry();
                    }
                    _state.IpLoading = false;
                }
            }

            if (!current)
                return;

            UpdateTray(info, flag, error);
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

        private void UpdateTray(IpInfo info, string flag, Exception error)
        {
            if (error != null || info == null)
            {
                _tray.SetIcon(Theme.AppIcon());
                _tray.SetTooltip("IP Tray Next");
                return;
            }

            Icon icon = FlagCache.LoadIcon(flag, 32, Tokens.Line);
            if (icon == null)
                icon = Theme.AppIcon();
            _tray.SetIcon(icon);
            _tray.SetTooltip("IP Tray Next · " + info.Ip);
        }

        private void ResetRetry()
        {
            _retryDelay = 30;
            if (_retryTimer != null)
                _retryTimer.Change(Timeout.Infinite, Timeout.Infinite);
        }

        private void ScheduleRetry()
        {
            if (_retryTimer == null)
                return;
            _retryTimer.Change(_retryDelay * 1000, Timeout.Infinite);
            _retryDelay = Math.Min(_retryDelay * 2, 600);
        }

        private void OnRetry(object state)
        {
            RefreshIpOnly();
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
            if (_ipTimer != null)
            {
                _ipTimer.Dispose();
                _ipTimer = null;
            }
            if (_retryTimer != null)
            {
                _retryTimer.Dispose();
                _retryTimer = null;
            }
        }
    }
}
