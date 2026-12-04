using System;
using System.Collections.Generic;
using System.Net.NetworkInformation;
using System.Text;
using System.Threading;

namespace IPTray.Net
{
    public sealed class NetworkWatcher : IDisposable
    {
        private readonly object _gate = new object();
        private Timer _debounce;
        private Timer _fallback;
        private string _last;
        private bool _disposed;

        public event EventHandler Changed;

        public void Start()
        {
            if (_disposed)
                return;
            _last = Fingerprint();
            NetworkChange.NetworkAddressChanged += OnNetworkChanged;
            NetworkChange.NetworkAvailabilityChanged += OnAvailabilityChanged;
            _debounce = new Timer(OnDebounce, null, Timeout.Infinite, Timeout.Infinite);
            _fallback = new Timer(OnFallback, null, 5000, 5000);
        }

        public void Stop()
        {
            if (!_disposed)
            {
                NetworkChange.NetworkAddressChanged -= OnNetworkChanged;
                NetworkChange.NetworkAvailabilityChanged -= OnAvailabilityChanged;
                _disposed = true;
            }
            if (_debounce != null)
            {
                _debounce.Dispose();
                _debounce = null;
            }
            if (_fallback != null)
            {
                _fallback.Dispose();
                _fallback = null;
            }
        }

        private void OnNetworkChanged(object sender, EventArgs e)
        {
            Schedule();
        }

        private void OnAvailabilityChanged(object sender, NetworkAvailabilityEventArgs e)
        {
            Schedule();
        }

        private void Schedule()
        {
            Timer timer = _debounce;
            if (timer != null)
            {
                try { timer.Change(500, Timeout.Infinite); }
                catch { }
            }
        }

        private void OnDebounce(object state)
        {
            RaiseIfChanged();
        }

        private void OnFallback(object state)
        {
            RaiseIfChanged();
        }

        private void RaiseIfChanged()
        {
            if (_disposed)
                return;
            string current = Fingerprint();
            lock (_gate)
            {
                if (string.Equals(current, _last, StringComparison.Ordinal))
                    return;
                _last = current;
            }
            EventHandler handler = Changed;
            if (handler != null)
                handler(this, EventArgs.Empty);
        }

        private static string Fingerprint()
        {
            try
            {
                List<string> parts = new List<string>();
                NetworkInterface[] interfaces = NetworkInterface.GetAllNetworkInterfaces();
                for (int i = 0; i < interfaces.Length; i++)
                {
                    NetworkInterface item = interfaces[i];
                    if (item.OperationalStatus != OperationalStatus.Up)
                        continue;
                    parts.Add(item.Id + "|" + item.Name + "|" + item.Description);
                    IPInterfaceProperties properties = item.GetIPProperties();
                    foreach (UnicastIPAddressInformation address in properties.UnicastAddresses)
                        parts.Add(address.Address.ToString());
                }
                parts.Sort(StringComparer.Ordinal);
                StringBuilder builder = new StringBuilder();
                for (int i = 0; i < parts.Count; i++)
                    builder.Append(parts[i]).Append('\n');
                return builder.ToString();
            }
            catch
            {
                return "";
            }
        }

        public void Dispose()
        {
            Stop();
        }
    }
}
