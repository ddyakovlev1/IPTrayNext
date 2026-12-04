namespace IPTray.Net
{
    public interface IIpClient
    {
        IpInfo Fetch(string proxyUrl);
    }
}
