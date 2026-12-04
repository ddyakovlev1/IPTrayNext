using System;
using System.Net;
using IPTray.Net;

namespace IPTray.Proxy
{
    public static class RuRouter
    {
        public static bool ShouldBypass(GeoList geo, string host)
        {
            if (geo == null || string.IsNullOrEmpty(host))
                return false;
            try
            {
                IPAddress address;
                if (IPAddress.TryParse(host, out address))
                    return geo.Contains(address);

                IPAddress[] addresses = Dns.GetHostAddresses(host);
                for (int i = 0; i < addresses.Length; i++)
                {
                    if (geo.Contains(addresses[i]))
                        return true;
                }
            }
            catch
            {
            }
            return false;
        }
    }
}
