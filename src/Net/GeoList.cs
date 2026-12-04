using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Numerics;
using System.Text;

namespace IPTray.Net
{
    public static class RU_GEO_URLS
    {
        public static readonly string[] Urls =
        {
            "https://www.ipdeny.com/ipblocks/data/countries/ru.zone",
            "https://www.ipdeny.com/ipv6/ipaddresses/blocks/ru.zone"
        };
    }

    public interface IGeoDownloader
    {
        string Get(string url, int timeoutMs);
    }

    public sealed class HttpGeoDownloader : IGeoDownloader
    {
        public string Get(string url, int timeoutMs)
        {
            try
            {
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            }
            catch
            {
            }

            HttpWebRequest request = (HttpWebRequest)WebRequest.Create(url);
            request.AllowAutoRedirect = false;
            request.Timeout = timeoutMs;
            request.ReadWriteTimeout = timeoutMs;
            request.UserAgent = "IPTray/1.0";
            using (HttpWebResponse response = (HttpWebResponse)request.GetResponse())
            using (StreamReader reader = new StreamReader(response.GetResponseStream(), Encoding.UTF8))
                return reader.ReadToEnd();
        }
    }

    public sealed class GeoList
    {
        private readonly List<BigInteger> _v4Starts = new List<BigInteger>();
        private readonly List<BigInteger> _v4Ends = new List<BigInteger>();
        private readonly List<BigInteger> _v6Starts = new List<BigInteger>();
        private readonly List<BigInteger> _v6Ends = new List<BigInteger>();
        private string _source = "";
        private int _size;

        private struct Range
        {
            public BigInteger Start;
            public BigInteger End;
        }

        public int Size
        {
            get { return _size; }
        }

        public static GeoList Parse(string text)
        {
            GeoList list = new GeoList();
            list._source = text ?? "";
            List<Range> v4 = new List<Range>();
            List<Range> v6 = new List<Range>();

            string[] lines = (text ?? "").Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (line.Length == 0 || line[0] == '#')
                    continue;
                int slash = line.IndexOf('/');
                if (slash <= 0)
                    continue;
                IPAddress address;
                if (!IPAddress.TryParse(line.Substring(0, slash), out address))
                    continue;
                int prefix;
                if (!int.TryParse(line.Substring(slash + 1), out prefix))
                    continue;

                int bits = address.AddressFamily == AddressFamily.InterNetwork ? 32 : 128;
                if (address.AddressFamily != AddressFamily.InterNetwork &&
                    address.AddressFamily != AddressFamily.InterNetworkV6)
                    continue;
                if (prefix < 0 || prefix > bits)
                    continue;

                BigInteger value = ToBig(address.GetAddressBytes());
                BigInteger all = (BigInteger.One << bits) - 1;
                BigInteger hostMask = prefix == 0 ? BigInteger.Zero : (BigInteger.One << (bits - prefix)) - 1;
                BigInteger mask = all ^ hostMask;
                Range range = new Range();
                range.Start = value & mask;
                range.End = range.Start | (all ^ mask);
                if (bits == 32)
                    v4.Add(range);
                else
                    v6.Add(range);
                list._size++;
            }

            Merge(v4, list._v4Starts, list._v4Ends);
            Merge(v6, list._v6Starts, list._v6Ends);
            return list;
        }

        private static void Merge(List<Range> ranges, List<BigInteger> starts, List<BigInteger> ends)
        {
            ranges.Sort(delegate(Range a, Range b) { return a.Start.CompareTo(b.Start); });
            for (int i = 0; i < ranges.Count; i++)
            {
                Range current = ranges[i];
                if (starts.Count > 0 && current.Start <= ends[ends.Count - 1] + 1)
                {
                    if (current.End > ends[ends.Count - 1])
                        ends[ends.Count - 1] = current.End;
                }
                else
                {
                    starts.Add(current.Start);
                    ends.Add(current.End);
                }
            }
        }

        public bool Contains(IPAddress address)
        {
            if (address == null)
                return false;
            if (address.AddressFamily == AddressFamily.InterNetwork)
                return Contains(_v4Starts, _v4Ends, address);
            if (address.AddressFamily == AddressFamily.InterNetworkV6)
                return Contains(_v6Starts, _v6Ends, address);
            return false;
        }

        private static bool Contains(List<BigInteger> starts, List<BigInteger> ends, IPAddress address)
        {
            if (starts.Count == 0)
                return false;
            BigInteger value = ToBig(address.GetAddressBytes());
            int index = starts.BinarySearch(value);
            if (index < 0)
                index = ~index - 1;
            return index >= 0 && value <= ends[index];
        }

        public static GeoList Download(IGeoDownloader downloader, int timeoutMs = 10000)
        {
            if (downloader == null)
                return new GeoList();

            StringBuilder all = new StringBuilder();
            int loaded = 0;
            string[] urls = RU_GEO_URLS.Urls;
            for (int i = 0; i < urls.Length; i++)
            {
                string text;
                try { text = downloader.Get(urls[i], timeoutMs); }
                catch { continue; }
                if (string.IsNullOrEmpty(text))
                    continue;
                if (all.Length > 0)
                    all.Append('\n');
                all.Append(text);
                loaded++;
            }
            if (loaded == 0)
                return new GeoList();
            return Parse(all.ToString());
        }

        public static GeoList Load(string path)
        {
            try
            {
                if (File.Exists(path))
                    return Parse(File.ReadAllText(path));
            }
            catch
            {
            }
            return new GeoList();
        }

        public void Save(string path)
        {
            string directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory))
                Directory.CreateDirectory(directory);
            string temp = path + ".tmp";
            File.WriteAllText(temp, _source ?? "", new UTF8Encoding(false));
            if (File.Exists(path))
                File.Replace(temp, path, null);
            else
                File.Move(temp, path);
        }

        public static bool IsStale(string path, TimeSpan maxAge)
        {
            try
            {
                if (!File.Exists(path))
                    return true;
                return DateTime.UtcNow - File.GetLastWriteTimeUtc(path) > maxAge;
            }
            catch
            {
                return true;
            }
        }

        private static BigInteger ToBig(byte[] bytes)
        {
            byte[] little = new byte[bytes.Length + 1];
            for (int i = 0; i < bytes.Length; i++)
                little[i] = bytes[bytes.Length - 1 - i];
            little[bytes.Length] = 0;
            return new BigInteger(little);
        }
    }
}
