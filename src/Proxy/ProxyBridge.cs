using System;
using System.Collections.Generic;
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
        private readonly object _lifecycleGate = new object();
        private ProxyConfig _config;
        private TcpListener _listener;
        private Thread _acceptThread;
        private volatile bool _running;
        private long _runGeneration;
        private int _port;
        private int _visibleConnections;
        private volatile bool _blocked;
        private string _lastError = "";
        private Func<bool> _tunnelCheck;
        private GeoList _geo;
        private readonly Dictionary<string, ProxyRoute> _routes = new Dictionary<string, ProxyRoute>();
        private readonly Dictionary<long, BridgeSession> _sessions = new Dictionary<long, BridgeSession>();
        private readonly HashSet<TcpClient> _pendingClients = new HashSet<TcpClient>();
        private long _nextSessionId;

        public event EventHandler StatusChanged;

        public bool Running { get { return _running; } }
        public int Port { get { return _port; } }
        public int Connections { get { lock (_gate) { return _visibleConnections; } } }
        public string LastError { get { return _lastError; } }
        public string HttpUrl { get { return "http://127.0.0.1:" + _port; } }

        public void Start(ProxyConfig config)
        {
            bool started = false;
            lock (_lifecycleGate)
            {
                if (_running)
                    return;
                if (config == null || !config.IsConfigured())
                    throw new BridgeException("Прокси не настроен");

                _config = config;
                _lastError = "";
                _blocked = false;
                long generation;
                lock (_gate)
                {
                    generation = ++_runGeneration;
                    _routes.Clear();
                    if (config.Routes != null)
                    {
                        foreach (KeyValuePair<string, string> pair in config.Routes)
                        {
                            ProxyRoute route;
                            if (!ProxyRoutes.TryParse(pair.Value, out route))
                                continue;
                            string host = ProxyRoutes.NormalizeHost(pair.Key);
                            if (host.Length == 0)
                                continue;
                            _routes[host] = route;
                        }
                    }
                    ResetSessionsLocked();
                    _pendingClients.Clear();
                }

                TcpListener listener = null;
                try
                {
                    listener = new TcpListener(IPAddress.Loopback, config.LocalPort);
                    listener.Start();
                    Thread acceptThread = new Thread(new ThreadStart(delegate { AcceptLoop(listener, generation, config); }));
                    acceptThread.IsBackground = true;
                    acceptThread.Name = "iptray-proxy";
                    lock (_gate)
                    {
                        _listener = listener;
                        _port = ((IPEndPoint)listener.LocalEndpoint).Port;
                        _acceptThread = acceptThread;
                        _running = true;
                    }
                    acceptThread.Start();
                    started = true;
                }
                catch (Exception ex)
                {
                    _lastError = ex.Message;
                    List<TcpClient> pending;
                    lock (_gate)
                    {
                        _running = false;
                        if (_runGeneration == generation)
                            _runGeneration++;
                        if (ReferenceEquals(_listener, listener))
                            _listener = null;
                        _acceptThread = null;
                        _port = 0;
                        pending = new List<TcpClient>(_pendingClients);
                        _pendingClients.Clear();
                        ResetSessionsLocked();
                    }
                    try { listener.Stop(); }
                    catch { }
                    CloseClients(pending);
                    throw new BridgeException("Не удалось открыть порт " + config.LocalPort, ex);
                }
            }
            if (started)
                RaiseStatus();
        }

        public void Stop()
        {
            lock (_lifecycleGate)
            {
                TcpListener listener;
                Thread acceptThread;
                List<TcpClient> pending;
                lock (_gate)
                {
                    _running = false;
                    _runGeneration++;
                    listener = _listener;
                    _listener = null;
                    acceptThread = _acceptThread;
                    _acceptThread = null;
                    pending = new List<TcpClient>(_pendingClients);
                    _pendingClients.Clear();
                    ResetSessionsLocked();
                }
                if (listener != null)
                {
                    try { listener.Stop(); }
                    catch { }
                }
                CloseClients(pending);
                if (acceptThread != null)
                {
                    try { acceptThread.Join(3000); }
                    catch { }
                }
                _port = 0;
            }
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
            lock (_gate)
            {
                status.Connections = _visibleConnections;
            }
            status.GeoLoaded = _geo != null;
            status.GeoNote = _geo != null ? "Список RU-сетей загружен" : "Список RU-сетей не загружен";
            return status;
        }

        public ProxyConnectionsSnapshot ConnectionsSnapshot()
        {
            lock (_gate)
            {
                ProxyConnectionsSnapshot snapshot = new ProxyConnectionsSnapshot();
                snapshot.Running = _running;
                snapshot.Error = _lastError ?? "";
                snapshot.Rules = new Dictionary<string, ProxyRoute>(StringComparer.OrdinalIgnoreCase);
                foreach (KeyValuePair<string, ProxyRoute> pair in _routes)
                {
                    if (!ProxyRoutes.IsInternalHost(pair.Key))
                        snapshot.Rules[pair.Key] = pair.Value;
                }
                snapshot.RuleCount = snapshot.Rules.Count;
                snapshot.Groups = new List<ProxyConnectionGroup>();

                Dictionary<string, ProxyConnectionGroup> groups = new Dictionary<string, ProxyConnectionGroup>(StringComparer.OrdinalIgnoreCase);
                Dictionary<string, long> newest = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
                Dictionary<string, int> masks = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

                foreach (BridgeSession session in _sessions.Values)
                {
                    if (session.Internal)
                        continue;

                    ProxyConnectionGroup group;
                    if (!groups.TryGetValue(session.Host, out group))
                    {
                        group = new ProxyConnectionGroup();
                        group.Host = session.Host;
                        group.HasRule = _routes.ContainsKey(session.Host);
                        groups[session.Host] = group;
                        newest[session.Host] = 0;
                        masks[session.Host] = 0;
                    }

                    group.Connections++;
                    masks[session.Host] = masks[session.Host] | (session.Route == ProxyRoute.Vpn ? 2 : 1);
                    if (session.Id > newest[session.Host])
                    {
                        newest[session.Host] = session.Id;
                        group.Route = session.Route;
                    }
                }

                foreach (ProxyConnectionGroup group in groups.Values)
                {
                    group.Mixed = masks[group.Host] == 3;
                    snapshot.Groups.Add(group);
                }

                snapshot.Groups.Sort(delegate(ProxyConnectionGroup left, ProxyConnectionGroup right)
                {
                    return StringComparer.OrdinalIgnoreCase.Compare(left.Host, right.Host);
                });
                return snapshot;
            }
        }

        public void SetRoute(string host, ProxyRoute route)
        {
            string normalized = ProxyRoutes.NormalizeHost(host);
            if (normalized.Length == 0)
                return;

            List<BridgeSession> closing = new List<BridgeSession>();
            lock (_gate)
            {
                _routes[normalized] = route;
                CollectSessionsLocked(normalized, closing);
            }
            CloseSessions(closing);
        }

        public void ResetRoute(string host)
        {
            string normalized = ProxyRoutes.NormalizeHost(host);
            if (normalized.Length == 0)
                return;

            List<BridgeSession> closing = new List<BridgeSession>();
            lock (_gate)
            {
                _routes.Remove(normalized);
                CollectSessionsLocked(normalized, closing);
            }
            CloseSessions(closing);
        }

        public void ResetRoutes()
        {
            List<BridgeSession> closing = new List<BridgeSession>();
            lock (_gate)
            {
                HashSet<string> hosts = new HashSet<string>(_routes.Keys, StringComparer.OrdinalIgnoreCase);
                foreach (BridgeSession session in _sessions.Values)
                {
                    if (hosts.Contains(session.Host))
                        closing.Add(session);
                }
                _routes.Clear();
            }
            CloseSessions(closing);
        }

        private void CollectSessionsLocked(string host, List<BridgeSession> closing)
        {
            foreach (BridgeSession session in _sessions.Values)
            {
                if (string.Equals(session.Host, host, StringComparison.OrdinalIgnoreCase))
                    closing.Add(session);
            }
        }

        private static void CloseSessions(List<BridgeSession> sessions)
        {
            for (int i = 0; i < sessions.Count; i++)
            {
                sessions[i].ClosedByPolicy = true;
                sessions[i].Close();
            }
        }

        private void AcceptLoop(TcpListener listener, long generation, ProxyConfig config)
        {
            while (IsRunActive(generation))
            {
                TcpClient client;
                try
                {
                    client = listener.AcceptTcpClient();
                }
                catch
                {
                    break;
                }

                bool accepted;
                lock (_gate)
                {
                    accepted = _running && _runGeneration == generation;
                    if (accepted)
                        _pendingClients.Add(client);
                }
                if (!accepted)
                {
                    CloseClient(client);
                    continue;
                }

                Thread thread = new Thread(new ThreadStart(delegate { HandleClient(client, generation, config); }));
                thread.IsBackground = true;
                try
                {
                    thread.Start();
                }
                catch
                {
                    RemovePendingClient(client);
                    CloseClient(client);
                }
            }
        }

        private void HandleClient(TcpClient client, long generation, ProxyConfig config)
        {
            BridgeSession session = null;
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
                        string host = ProxyRoutes.NormalizeHost(request.Host);
                        if (host.Length == 0)
                            throw new BridgeException("Не указан адрес назначения");
                        bool internalHost = ProxyRoutes.IsInternalHost(host);
                        bool ruBypass = config.IgnoreRu && RuRouter.ShouldBypass(_geo, host);
                        CheckTunnel();
                        session = RegisterSession(client, host, request.Port, internalHost, ruBypass, generation, config);
                        RaiseStatus();
                        if (request.IsConnect)
                            HandleConnect(stream, request, rest, session);
                        else
                            HandleHttp(stream, request, rest, lines, session);
                    }
                    catch (Exception ex)
                    {
                        if (ShouldRecordError(session, generation))
                            _lastError = ex.Message;
                        TrySend502(stream, ex.Message);
                    }
                }
            }
            catch (Exception ex)
            {
                if (ShouldRecordError(session, generation))
                    _lastError = ex.Message;
            }
            finally
            {
                RemoveSession(session);
                if (session == null)
                    RemovePendingClient(client);
                RaiseStatus();
            }
        }

        private void HandleConnect(NetworkStream client, ProxyRequest request, byte[] rest, BridgeSession session)
        {
            ProxyConfig config = session.Config;
            TcpClient upstream;
            if (session.Route == ProxyRoute.Vpn)
                upstream = BridgeNet.ConnectTcp(request.Host, request.Port, 20000, session.SetUpstream);
            else if (config.Type == "socks5")
                upstream = Socks5Client.ConnectAndAuthenticate(config.Host, config.Port, request.Host, request.Port, config.Username, config.Password, 20000, session.SetUpstream);
            else
                upstream = new HttpUpstream(config.Host, config.Port, config.Username, config.Password, 20000).Connect(request.Host, request.Port, session.SetUpstream);

            session.SetUpstream(upstream);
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

        private void HandleHttp(NetworkStream client, ProxyRequest request, byte[] rest, string[] lines, BridgeSession session)
        {
            ProxyConfig config = session.Config;
            TcpClient upstream;
            string requestHead;

            if (session.Route == ProxyRoute.Vpn)
            {
                upstream = BridgeNet.ConnectTcp(request.Host, request.Port, 20000, session.SetUpstream);
                requestHead = BuildRequest(request, lines, false, false, config);
            }
            else if (config.Type == "socks5")
            {
                upstream = Socks5Client.ConnectAndAuthenticate(config.Host, config.Port, request.Host, request.Port, config.Username, config.Password, 20000, session.SetUpstream);
                requestHead = BuildRequest(request, lines, false, false, config);
            }
            else
            {
                upstream = new HttpUpstream(config.Host, config.Port, config.Username, config.Password, 20000).OpenRaw(session.SetUpstream);
                requestHead = BuildRequest(request, lines, true, true, config);
            }

            session.SetUpstream(upstream);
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

        private string BuildRequest(ProxyRequest request, string[] lines, bool absolute, bool addAuth, ProxyConfig config)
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
            if (addAuth && (!string.IsNullOrEmpty(config.Username) || !string.IsNullOrEmpty(config.Password)))
            {
                builder.Append("Proxy-Authorization: Basic ")
                    .Append(Convert.ToBase64String(Encoding.UTF8.GetBytes(config.Username + ":" + config.Password)))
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

        private BridgeSession RegisterSession(
            TcpClient client,
            string host,
            int port,
            bool internalHost,
            bool ruBypass,
            long generation,
            ProxyConfig config)
        {
            lock (_gate)
            {
                if (!_running || _runGeneration != generation)
                    throw new BridgeException("Мост остановлен");

                _pendingClients.Remove(client);
                ProxyRoute route;
                if (internalHost)
                    route = ProxyRoute.Proxy;
                else if (!_routes.TryGetValue(host, out route))
                    route = ruBypass ? ProxyRoute.Vpn : ProxyRoute.Proxy;

                BridgeSession session = new BridgeSession(++_nextSessionId, host, port, route, internalHost, client, config);
                _sessions.Add(session.Id, session);
                if (!internalHost)
                    _visibleConnections++;
                return session;
            }
        }

        private void RemoveSession(BridgeSession session)
        {
            if (session == null)
                return;
            lock (_gate)
            {
                if (_sessions.Remove(session.Id) && !session.Internal)
                    _visibleConnections--;
            }
        }

        private void RemovePendingClient(TcpClient client)
        {
            if (client == null)
                return;
            lock (_gate)
            {
                _pendingClients.Remove(client);
            }
        }

        private bool IsRunActive(long generation)
        {
            lock (_gate)
            {
                return _running && _runGeneration == generation;
            }
        }

        private bool ShouldRecordError(BridgeSession session, long generation)
        {
            return session == null ? IsRunActive(generation) : !session.ClosedByPolicy;
        }

        private void ResetSessionsLocked()
        {
            foreach (BridgeSession session in _sessions.Values)
                session.Close();
            _sessions.Clear();
            _visibleConnections = 0;
        }

        private static void CloseClients(List<TcpClient> clients)
        {
            for (int i = 0; i < clients.Count; i++)
                CloseClient(clients[i]);
        }

        private static void CloseClient(TcpClient client)
        {
            if (client == null)
                return;
            try { client.Close(); }
            catch { }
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

        private sealed class BridgeSession
        {
            private readonly object _sync = new object();

            public long Id;
            public string Host;
            public int Port;
            public ProxyRoute Route;
            public DateTime StartedUtc;
            public bool Internal;
            public volatile bool ClosedByPolicy;
            public TcpClient Client;
            public TcpClient Upstream;
            public ProxyConfig Config;

            public BridgeSession(long id, string host, int port, ProxyRoute route, bool internalHost, TcpClient client, ProxyConfig config)
            {
                Id = id;
                Host = host;
                Port = port;
                Route = route;
                Internal = internalHost;
                Client = client;
                Config = config;
                StartedUtc = DateTime.UtcNow;
            }

            public void SetUpstream(TcpClient upstream)
            {
                lock (_sync)
                {
                    if (!ClosedByPolicy)
                    {
                        Upstream = upstream;
                        return;
                    }
                }
                CloseQuietly(upstream);
            }

            public void Close()
            {
                TcpClient client;
                TcpClient upstream;
                lock (_sync)
                {
                    ClosedByPolicy = true;
                    client = Client;
                    upstream = Upstream;
                    Client = null;
                    Upstream = null;
                }
                CloseQuietly(client);
                CloseQuietly(upstream);
            }

            private static void CloseQuietly(TcpClient client)
            {
                if (client == null)
                    return;
                try { client.Close(); }
                catch { }
            }
        }
    }
}
