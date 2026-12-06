using System;
using System.Net.Sockets;
using System.Text;

namespace IPTray.Proxy
{
    public sealed class HttpUpstream
    {
        private readonly string _host;
        private readonly int _port;
        private readonly string _username;
        private readonly string _password;
        private readonly int _timeoutMs;

        public HttpUpstream(string host, int port, string username, string password, int timeoutMs)
        {
            _host = host;
            _port = port;
            _username = username ?? "";
            _password = password ?? "";
            _timeoutMs = timeoutMs;
        }

        public TcpClient OpenRaw()
        {
            return OpenRaw(null);
        }

        public TcpClient OpenRaw(Action<TcpClient> onSocketCreated)
        {
            return BridgeNet.ConnectTcp(_host, _port, _timeoutMs, onSocketCreated);
        }

        public TcpClient Connect(string targetHost, int targetPort)
        {
            return Connect(targetHost, targetPort, null);
        }

        public TcpClient Connect(string targetHost, int targetPort, Action<TcpClient> onSocketCreated)
        {
            TcpClient client = BridgeNet.ConnectTcp(_host, _port, _timeoutMs, onSocketCreated);
            try
            {
                NetworkStream stream = client.GetStream();
                stream.ReadTimeout = _timeoutMs;
                stream.WriteTimeout = _timeoutMs;
                string target = FormatHostPort(targetHost, targetPort);
                StringBuilder head = new StringBuilder();
                head.Append("CONNECT ").Append(target).Append(" HTTP/1.1\r\n");
                head.Append("Host: ").Append(target).Append("\r\n");
                head.Append("Proxy-Connection: Keep-Alive\r\n");
                if (_username.Length > 0 || _password.Length > 0)
                    head.Append("Proxy-Authorization: Basic ").Append(BasicToken()).Append("\r\n");
                head.Append("\r\n");
                byte[] data = Encoding.ASCII.GetBytes(head.ToString());
                stream.Write(data, 0, data.Length);

                string status = ReadLine(stream);
                string[] parts = status.Split(' ');
                int code;
                if (parts.Length < 2 || !int.TryParse(parts[1], out code))
                    throw new BridgeException("Прокси вернул некорректный ответ");
                while (true)
                {
                    string line = ReadLine(stream);
                    if (line.Length == 0)
                        break;
                }
                if (code == 407)
                    throw new BridgeException("Неверный логин или пароль прокси");
                if (code != 200)
                    throw new BridgeException("Прокси ответил HTTP " + code);
                return client;
            }
            catch
            {
                client.Close();
                throw;
            }
        }

        public string ProxyAuthorization()
        {
            return "Proxy-Authorization: Basic " + BasicToken() + "\r\n";
        }

        private string BasicToken()
        {
            return Convert.ToBase64String(Encoding.UTF8.GetBytes(_username + ":" + _password));
        }

        public static string FormatHostPort(string host, int port)
        {
            if (host.IndexOf(':') >= 0)
                return "[" + host + "]:" + port;
            return host + ":" + port;
        }

        private static string ReadLine(NetworkStream stream)
        {
            StringBuilder builder = new StringBuilder();
            while (true)
            {
                int value = stream.ReadByte();
                if (value < 0)
                    throw new BridgeException("Прокси закрыл соединение");
                if (value == '\r')
                    continue;
                if (value == '\n')
                    return builder.ToString();
                builder.Append((char)value);
                if (builder.Length > 8192)
                    throw new BridgeException("Слишком длинная строка ответа прокси");
            }
        }
    }
}
