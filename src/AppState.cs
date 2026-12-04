using IPTray.Net;

namespace IPTray
{
    public sealed class AppState
    {
        public IpInfo Ip;
        public bool IpLoading;
        public string IpError = "";
        public string FlagPath = "";
        public double? Ping;
        public bool PingLoading;

        public bool KillSwitchOn;
        public bool KillSwitchAvailable;
        public string KillSwitchError = "";

        public bool ProxyConfigured;
        public bool ProxyEnabled;
        public bool ProxyRunning;
        public bool ProxyBlocked;
        public string ProxyError = "";
        public int LocalPort = 18080;

        public bool TimezoneOn;
        public bool TimezoneAvailable;
        public string ZoneIp = "";
        public string ZoneReal = "";

        public bool AutostartOn;
        public bool AutostartAvailable;
    }
}
