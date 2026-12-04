using System;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using IPTray.System;

namespace IPTray.Proxy
{
    public interface IRegistryStore
    {
        object Read(string name);
        void Write(string name, object value);
        void Delete(string name);
    }

    public sealed class RegistryStore : IRegistryStore
    {
        private const string KeyPath = @"Software\Microsoft\Windows\CurrentVersion\Internet Settings";

        public object Read(string name)
        {
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(KeyPath))
                return key == null ? null : key.GetValue(name);
        }

        public void Write(string name, object value)
        {
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(KeyPath))
            {
                if (key == null)
                    return;
                if (name == "ProxyEnable")
                    key.SetValue(name, value, RegistryValueKind.DWord);
                else
                    key.SetValue(name, Convert.ToString(value), RegistryValueKind.String);
            }
        }

        public void Delete(string name)
        {
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(KeyPath, true))
            {
                if (key != null)
                    key.DeleteValue(name, false);
            }
        }
    }

    public sealed class SystemProxy
    {
        private const string Override = "127.0.0.1;localhost;<local>";
        private readonly IRegistryStore _store;
        private int _lastPort;

        [DllImport("wininet.dll", CharSet = CharSet.Unicode)]
        private static extern bool InternetSetOptionW(IntPtr handle, int option, IntPtr buffer, int length);

        public SystemProxy(IRegistryStore store)
        {
            _store = store;
        }

        public SystemProxyBackup Backup { get; set; }
        public bool Owned { get; set; }

        public bool Apply(int port)
        {
            if (Owned && Matches(port))
                return true;
            if (Owned)
                Restore();

            Backup = Snapshot();
            try
            {
                WriteBackup(new SystemProxyBackup
                {
                    ProxyEnable = 1,
                    ProxyServer = "127.0.0.1:" + port,
                    ProxyOverride = Override,
                    AutoConfigUrl = null
                });
            }
            catch
            {
                // A partial write must not leave Windows pointing at a dead bridge.
                try { WriteBackup(Backup); }
                catch { }
                Backup = null;
                Notify();
                return false;
            }
            Owned = true;
            _lastPort = port;
            Notify();
            return true;
        }

        public void Restore()
        {
            if (!Owned)
                return;
            bool ours = Matches(_lastPort);
            if (Backup != null && ours)
                WriteBackup(Backup);
            Owned = false;
            Backup = null;
            _lastPort = 0;
            Notify();
        }

        public void Recover()
        {
            if (!Owned)
                return;
            if (Backup != null && Matches(0))
                WriteBackup(Backup);
            Owned = false;
            Backup = null;
            _lastPort = 0;
            Notify();
        }

        public bool Matches(int port)
        {
            int enabled;
            try { enabled = Convert.ToInt32(_store.Read("ProxyEnable")); }
            catch { enabled = 0; }
            if (enabled != 1)
                return false;
            string server = Convert.ToString(_store.Read("ProxyServer"));
            if (port > 0)
                return server == "127.0.0.1:" + port;
            return server != null && server.StartsWith("127.0.0.1:", StringComparison.Ordinal);
        }

        private SystemProxyBackup Snapshot()
        {
            SystemProxyBackup backup = new SystemProxyBackup();
            try { backup.ProxyEnable = Convert.ToInt32(_store.Read("ProxyEnable")); }
            catch { backup.ProxyEnable = 0; }
            backup.ProxyServer = Convert.ToString(_store.Read("ProxyServer")) ?? "";
            backup.ProxyOverride = Convert.ToString(_store.Read("ProxyOverride")) ?? "";
            backup.AutoConfigUrl = _store.Read("AutoConfigURL") as string;
            return backup;
        }

        private void WriteBackup(SystemProxyBackup backup)
        {
            _store.Write("ProxyEnable", backup.ProxyEnable);
            _store.Write("ProxyServer", backup.ProxyServer ?? "");
            _store.Write("ProxyOverride", backup.ProxyOverride ?? "");
            if (string.IsNullOrEmpty(backup.AutoConfigUrl))
                _store.Delete("AutoConfigURL");
            else
                _store.Write("AutoConfigURL", backup.AutoConfigUrl);
        }

        private static void Notify()
        {
            try
            {
                InternetSetOptionW(IntPtr.Zero, 39, IntPtr.Zero, 0);
                InternetSetOptionW(IntPtr.Zero, 37, IntPtr.Zero, 0);
            }
            catch
            {
            }
        }
    }
}
