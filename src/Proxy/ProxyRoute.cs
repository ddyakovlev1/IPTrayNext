using System;

namespace IPTray.Proxy
{
    public enum ProxyRoute
    {
        Proxy,
        Vpn
    }

    public static class ProxyRoutes
    {
        public const string ProxyValue = "proxy";
        public const string VpnValue = "vpn";

        private const string IpWhoHost = "ipwho.is";
        private const string FlagCdnHost = "flagcdn.com";

        public static string NormalizeHost(string host)
        {
            return (host ?? "").Trim().TrimEnd('.').ToLowerInvariant();
        }

        public static bool IsInternalHost(string host)
        {
            string normalized = NormalizeHost(host);
            return IsHostOrSubdomain(normalized, IpWhoHost) || IsHostOrSubdomain(normalized, FlagCdnHost);
        }

        public static bool TryParse(string value, out ProxyRoute route)
        {
            string text = (value ?? "").Trim();
            if (string.Equals(text, ProxyValue, StringComparison.OrdinalIgnoreCase))
            {
                route = ProxyRoute.Proxy;
                return true;
            }
            if (string.Equals(text, VpnValue, StringComparison.OrdinalIgnoreCase))
            {
                route = ProxyRoute.Vpn;
                return true;
            }
            route = ProxyRoute.Proxy;
            return false;
        }

        public static string ToValue(ProxyRoute route)
        {
            return route == ProxyRoute.Vpn ? VpnValue : ProxyValue;
        }

        private static bool IsHostOrSubdomain(string host, string domain)
        {
            return host == domain || host.EndsWith("." + domain, StringComparison.Ordinal);
        }
    }
}
