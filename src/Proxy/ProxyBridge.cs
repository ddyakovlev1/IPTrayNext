using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using IPTray.Net;

namespace IPTray.Proxy
{
    public sealed class BridgeException : Exception
    {
        public BridgeException(string message) : base(message)
        {
        }

        public BridgeException(string message, Exception inner) : base(message, inner)
        {
        }
    }

    public sealed class ProxyStatus
    {
        public bool Configured;
        public bool Enabled;
        public bool Running;
        public bool Blocked;
        public string Error = "";
        public int LocalPort;
        public int Connections;
        public bool GeoLoaded;
        public string GeoNote = "";
    }

    public sealed class UpstreamTestResult
    {
        public bool Ok;
        public string Message = "";
    }

    public sealed class ProxyRequest
    {
        public string Method = "";
        public string Host = "";
        public int Port;
        public string AbsoluteUri = "";
        public string Version = "HTTP/1.1";
        public bool IsConnect;

        public static ProxyRequest Parse(string requestLine, string headers)
        {
            string[] parts = (requestLine ?? "").Trim().Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 2)
                throw new BridgeException("Некорректный HTTP-запрос");

            ProxyRequest request = new ProxyRequest();
            request.Method = parts[0];
            request.Version = parts.Length > 2 ? parts[2] : "HTTP/1.1";
            string target = parts[1];

            if (string.Equals(request.Method, "CONNECT", StringComparison.OrdinalIgnoreCase))
            {
                request.IsConnect = true;
                string host;
                int port;
                SplitHostPort(target, 0, out host, out port);
                request.Host = host;
                request.Port = port;
                return request;
            }

            if (target.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                target.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                Uri uri;
                if (!Uri.TryCreate(target, UriKind.Absolute, out uri))
                    throw new BridgeException("Некорректный адрес в запросе");
                request.Host = uri.Host;
                request.Port = uri.Port;
                request.AbsoluteUri = uri.PathAndQuery;
                return request;
            }

            string hostHeader = FindHeader(headers, "Host");
            if (string.IsNullOrEmpty(hostHeader))
                throw new BridgeException("В запросе нет заголовка Host");
            string originHost;
            int originPort;
            SplitHostPort(hostHeader, 80, out originHost, out originPort);
            request.Host = originHost;
            request.Port = originPort;
            request.AbsoluteUri = target;
            return request;
        }

        private static string FindHeader(string headers, string name)
        {
            if (string.IsNullOrEmpty(headers))
                return "";
            string[] lines = headers.Split(new string[] { "\r\n" }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < lines.Length; i++)
            {
                int colon = lines[i].IndexOf(':');
                if (colon <= 0)
                    continue;
                if (string.Equals(lines[i].Substring(0, colon).Trim(), name, StringComparison.OrdinalIgnoreCase))
                    return lines[i].Substring(colon + 1).Trim();
            }
            return "";
        }

        private static void SplitHostPort(string value, int defaultPort, out string host, out int port)
        {
            value = (value ?? "").Trim();
            if (value.StartsWith("[", StringComparison.Ordinal))
            {
                int end = value.IndexOf("]:", StringComparison.Ordinal);
                if (end < 0)
                    throw new BridgeException("Некорректный адрес назначения");
                host = value.Substring(1, end - 1);
                port = ParsePort(value.Substring(end + 2));
                return;
            }

            int colon = value.LastIndexOf(':');
            if (colon < 0)
            {
                if (defaultPort <= 0)
                    throw new BridgeException("Некорректный адрес назначения");
                host = value;
                port = defaultPort;
                return;
            }
            host = value.Substring(0, colon);
            port = ParsePort(value.Substring(colon + 1));
        }

        private static int ParsePort(string text)
        {
            int port;
            if (!int.TryParse(text.Trim(), out port) || port < 1 || port > 65535)
                throw new BridgeException("Некорректный порт назначения");
            return port;
        }
    }

    public sealed class ProxyBridge : IDisposable
    {
        private readonly object _gate = new object();
        private ProxyConfig _config;
        private TcpListener _listener;
        private Thread _acceptThread;
        private volatile bool _running;
        private int _port;
        private int _connections;
        private volatile bool _blocked;
        private string _lastError = "";
        private Func<bool> _tunnelCheck;
        private GeoList _geo;

        public event EventHandler StatusChanged;

        public bool Running { get { return _running; } }
        public int Port { get { return _port; } }
        public int Connections { get { return _connections; } }
        public string LastError { get { return _lastError; } }
        public string HttpUrl { get { return "http://127.0.0.1:" + _port; } }

        public void Start(ProxyConfig config)
        {
            if (_running)
                return;
            if (config == null || !config.IsConfigured())
                throw new BridgeException("Прокси не настроен");

            _config = config;
            _lastError = "";
            _blocked = false;
            try
            {
                _listener = new TcpListener(IPAddress.Loopback, config.LocalPort);
                _listener.Start();
                _port = ((IPEndPoint)_listener.LocalEndpoint).Port;
                _running = true;
                _acceptThread = new Thread(new ThreadStart(AcceptLoop));
                _acceptThread.IsBackground = true;
                _acceptThread.Name = "iptray-proxy";
                _acceptThread.Start();
                RaiseStatus();
            }
            catch (Exception ex)
            {
                _lastError = ex.Message;
                _running = false;
                if (_listener != null)
                {
                    try { _listener.Stop(); }
                    catch { }
                    _listener = null;
                }
                throw new BridgeException("Не удалось открыть порт " + config.LocalPort, ex);
            }
        }

        public void Stop()
        {
            _running = false;
            if (_listener != null)
            {
                try { _listener.Stop(); }
                catch { }
                _listener = null;
            }
            if (_acceptThread != null)
            {
                try { _acceptThread.Join(3000); }
                catch { }
                _acceptThread = null;
            }
            _port = 0;
            RaiseStatus();
        }

        public void SetTunnelCheck(Func<bool> check)
        {
            _tunnelCheck = check;
        }

        public void SetGeoList(GeoList geo)
        {
            _geo = geo;
        }

        public ProxyStatus Status()
        {
            ProxyStatus status = new ProxyStatus();
            status.Configured = _config != null && _config.IsConfigured();
            status.Enabled = _config != null && _config.Enabled;
            status.Running = _running;
            status.Blocked = _blocked;
            status.Error = _lastError ?? "";
            status.LocalPort = _port;
            status.Connections = _connections;
            status.GeoLoaded = _geo != null;
            status.GeoNote = _geo != null ? "Список RU-сетей загружен" : "Список RU-сетей не загружен";
            return status;
        }

        private void AcceptLoop()
        {
            while (_running)
            {
                TcpClient client;
                try
                {
                    client = _listener.AcceptTcpClient();
                }
                catch
                {
                    break;
                }
                Thread thread = new Thread(new ThreadStart(delegate { HandleClient(client); }));
                thread.IsBackground = true;
                thread.Start();
            }
        }

        private void HandleClient(TcpClient client)
        {
            Interlocked.Increment(ref _connections);
            RaiseStatus();
            try
            {
                using (client)
                {
                    NetworkStream stream = client.GetStream();
                    stream.ReadTimeout = 20000;
                    stream.WriteTimeout = 20000;
                    try
                    {
                        byte[] rest;
                        string head = ReadHead(stream, out rest);
                        string[] lines = head.Split(new string[] { "\r\n" }, StringSplitOptions.None);
                        if (lines.Length == 0 || lines[0].Length == 0)
                            throw new BridgeException("Некорректный HTTP-запрос");
                        string headers = lines.Length > 1
                            ? string.Join("\r\n", lines, 1, lines.Length - 1)
                            : "";
                        ProxyRequest request = ProxyRequest.Parse(lines[0], headers);
                        if (request.IsConnect)
                            HandleConnect(stream, request, rest);
                        else
                            HandleHttp(stream, request, rest, lines);
                    }
                    catch (Exception ex)
                    {
                        _lastError = ex.Message;
                        TrySend502(stream, ex.Message);
                    }
                }
            }
            catch (Exception ex)
            {
                _lastError = ex.Message;
            }
            finally
            {
                Interlocked.Decrement(ref _connections);
                RaiseStatus();
            }
        }

        private void HandleConnect(NetworkStream client, ProxyRequest request, byte[] rest)
        {
            CheckTunnel();
            TcpClient upstream;
            if (_config.IgnoreRu && RuRouter.ShouldBypass(_geo, request.Host))
                upstream = BridgeNet.ConnectTcp(request.Host, request.Port, 20000);
            else if (_config.Type == "socks5")
                upstream = Socks5Client.ConnectAndAuthenticate(_config.Host, _config.Port, request.Host, request.Port, _config.Username, _config.Password, 20000);
            else
                upstream = new HttpUpstream(_config.Host, _config.Port, _config.Username, _config.Password, 20000).Connect(request.Host, request.Port);

            using (upstream)
            {
                NetworkStream up = upstream.GetStream();
                up.ReadTimeout = 20000;
                up.WriteTimeout = 20000;
                byte[] established = Encoding.ASCII.GetBytes("HTTP/1.1 200 Connection Established\r\n\r\n");
                client.Write(established, 0, established.Length);
                if (rest != null && rest.Length > 0)
                    up.Write(rest, 0, rest.Length);
                _lastError = "";
                _blocked = false;
                // The 20s timeout covers the upstream handshake only; long-lived
                // SSH/SSE/WebSocket relays must not be cut for inactivity.
                client.ReadTimeout = Timeout.Infinite;
                client.WriteTimeout = Timeout.Infinite;
                up.ReadTimeout = Timeout.Infinite;
                up.WriteTimeout = Timeout.Infinite;
                Relay(client, up);
            }
        }

        private void HandleHttp(NetworkStream client, ProxyRequest request, byte[] rest, string[] lines)
        {
            CheckTunnel();
            TcpClient upstream;
            string requestHead;
            bool bypass = _config.IgnoreRu && RuRouter.ShouldBypass(_geo, request.Host);

            if (bypass)
            {
                upstream = BridgeNet.ConnectTcp(request.Host, request.Port, 20000);
                requestHead = BuildRequest(request, lines, false, false);
            }
            else if (_config.Type == "socks5")
            {
                upstream = Socks5Client.ConnectAndAuthenticate(_config.Host, _config.Port, request.Host, request.Port, _config.Username, _config.Password, 20000);
                requestHead = BuildRequest(request, lines, false, false);
            }
            else
            {
                upstream = new HttpUpstream(_config.Host, _config.Port, _config.Username, _config.Password, 20000).OpenRaw();
                requestHead = BuildRequest(request, lines, true, true);
            }

            using (upstream)
            {
                NetworkStream up = upstream.GetStream();
                up.ReadTimeout = 20000;
                up.WriteTimeout = 20000;
                byte[] head = Encoding.ASCII.GetBytes(requestHead);
                up.Write(head, 0, head.Length);
                if (rest != null && rest.Length > 0)
                    up.Write(rest, 0, rest.Length);
                _lastError = "";
                _blocked = false;
                // The 20s timeout covers the upstream handshake only; long-lived
                // SSH/SSE/WebSocket relays must not be cut for inactivity.
                client.ReadTimeout = Timeout.Infinite;
                client.WriteTimeout = Timeout.Infinite;
                up.ReadTimeout = Timeout.Infinite;
                up.WriteTimeout = Timeout.Infinite;
                Relay(client, up);
            }
        }

        private string BuildRequest(ProxyRequest request, string[] lines, bool absolute, bool addAuth)
        {
            string target = absolute
                ? "http://" + HttpUpstream.FormatHostPort(request.Host, request.Port) + request.AbsoluteUri
                : request.AbsoluteUri;
            StringBuilder builder = new StringBuilder();
            builder.Append(request.Method).Append(' ').Append(target).Append(' ').Append(request.Version).Append("\r\n");
            for (int i = 1; i < lines.Length; i++)
            {
                string line = lines[i];
                int colon = line.IndexOf(':');
                if (colon <= 0)
                    continue;
                string name = line.Substring(0, colon).Trim().ToLowerInvariant();
                if (name == "proxy-connection" || name == "proxy-authorization" ||
                    name == "connection" || name == "keep-alive")
                    continue;
                builder.Append(line).Append("\r\n");
            }
            builder.Append("Connection: close\r\n");
            if (addAuth && (!string.IsNullOrEmpty(_config.Username) || !string.IsNullOrEmpty(_config.Password)))
            {
                builder.Append("Proxy-Authorization: Basic ")
                    .Append(Convert.ToBase64String(Encoding.UTF8.GetBytes(_config.Username + ":" + _config.Password)))
                    .Append("\r\n");
            }
            builder.Append("\r\n");
            return builder.ToString();
        }

        private void Relay(NetworkStream client, NetworkStream upstream)
        {
            Thread thread = new Thread(new ThreadStart(delegate { Copy(upstream, client); }));
            thread.IsBackground = true;
            thread.Start();
            Copy(client, upstream);
            try { thread.Join(3000); }
            catch { }
        }

        private static void Copy(NetworkStream source, NetworkStream destination)
        {
            try
            {
                byte[] buffer = new byte[65536];
                while (true)
                {
                    int read = source.Read(buffer, 0, buffer.Length);
                    if (read <= 0)
                        break;
                    destination.Write(buffer, 0, read);
                }
            }
            catch
            {
            }
            finally
            {
                try { destination.Close(); }
                catch { }
            }
        }

        private void CheckTunnel()
        {
            if (_tunnelCheck != null && !_tunnelCheck())
            {
                _blocked = true;
                throw new BridgeException("Нет туннеля Happ");
            }
        }

        private static string ReadHead(NetworkStream stream, out byte[] rest)
        {
            MemoryStream data = new MemoryStream();
            byte[] buffer = new byte[4096];
            while (true)
            {
                int read = stream.Read(buffer, 0, buffer.Length);
                if (read <= 0)
                    throw new BridgeException("Клиент закрыл соединение");
                data.Write(buffer, 0, read);
                byte[] all = data.ToArray();
                int index = IndexOf(all, Encoding.ASCII.GetBytes("\r\n\r\n"));
                if (index >= 0)
                {
                    string head = Encoding.ASCII.GetString(all, 0, index);
                    rest = new byte[all.Length - index - 4];
                    Array.Copy(all, index + 4, rest, 0, rest.Length);
                    return head;
                }
                if (all.Length > 65536)
                    throw new BridgeException("Слишком большой заголовок запроса");
            }
        }

        private static int IndexOf(byte[] data, byte[] pattern)
        {
            for (int i = 0; i <= data.Length - pattern.Length; i++)
            {
                bool match = true;
                for (int j = 0; j < pattern.Length; j++)
                {
                    if (data[i + j] != pattern[j])
                    {
                        match = false;
                        break;
                    }
                }
                if (match)
                    return i;
            }
            return -1;
        }

        private static void TrySend502(NetworkStream stream, string message)
        {
            if (stream == null)
                return;
            try
            {
                byte[] body = Encoding.UTF8.GetBytes(message ?? "Ошибка прокси");
                string head = "HTTP/1.1 502 Bad Gateway\r\nContent-Type: text/plain; charset=utf-8\r\n" +
                    "Content-Length: " + body.Length + "\r\nConnection: close\r\n\r\n";
                byte[] headBytes = Encoding.ASCII.GetBytes(head);
                stream.Write(headBytes, 0, headBytes.Length);
                stream.Write(body, 0, body.Length);
            }
            catch
            {
            }
        }

        private void RaiseStatus()
        {
            EventHandler handler = StatusChanged;
            if (handler != null)
                handler(this, EventArgs.Empty);
        }

        public static UpstreamTestResult TestUpstream(ProxyConfig config, int timeoutMs = 15000)
        {
            ProxyConfig local = new ProxyConfig();
            local.Enabled = true;
            local.Type = config.Type;
            local.Host = config.Host;
            local.Port = config.Port;
            local.Username = config.Username;
            local.Password = config.Password;
            local.LocalPort = 0;
            local.IgnoreRu = false;

            ProxyBridge bridge = new ProxyBridge();
            try
            {
                bridge.Start(local);
                IpInfo info = IpClient.Fetch(bridge.HttpUrl, timeoutMs);
                UpstreamTestResult result = new UpstreamTestResult();
                result.Ok = true;
                result.Message = info.Ip + " · " + info.Country;
                return result;
            }
            catch (Exception ex)
            {
                UpstreamTestResult result = new UpstreamTestResult();
                result.Ok = false;
                result.Message = ex.Message;
                if (!string.IsNullOrEmpty(bridge.LastError) && bridge.LastError != ex.Message)
                    result.Message += " · " + bridge.LastError;
                return result;
            }
            finally
            {
                bridge.Stop();
            }
        }

        public void Dispose()
        {
            Stop();
        }
    }
}
