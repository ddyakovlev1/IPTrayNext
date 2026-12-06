using System;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace IPTray.Proxy
{
    public static class Socks5Client
    {
        public static byte[] BuildAuth(string username, string password)
        {
            byte[] user = Encoding.UTF8.GetBytes(username ?? "");
            byte[] pass = Encoding.UTF8.GetBytes(password ?? "");
            if (user.Length > 255 || pass.Length > 255)
                throw new BridgeException("Слишком длинный логин или пароль прокси");
            byte[] result = new byte[3 + user.Length + pass.Length];
            result[0] = 1;
            result[1] = (byte)user.Length;
            Array.Copy(user, 0, result, 2, user.Length);
            result[2 + user.Length] = (byte)pass.Length;
            Array.Copy(pass, 0, result, 3 + user.Length, pass.Length);
            return result;
        }

        public static TcpClient ConnectAndAuthenticate(
            string proxyHost,
            int proxyPort,
            string targetHost,
            int targetPort,
            string username,
            string password,
            int timeoutMs)
        {
            return ConnectAndAuthenticate(proxyHost, proxyPort, targetHost, targetPort, username, password, timeoutMs, null);
        }

        public static TcpClient ConnectAndAuthenticate(
            string proxyHost,
            int proxyPort,
            string targetHost,
            int targetPort,
            string username,
            string password,
            int timeoutMs,
            Action<TcpClient> onSocketCreated)
        {
            TcpClient client = null;
            try
            {
                client = BridgeNet.ConnectTcp(proxyHost, proxyPort, timeoutMs, onSocketCreated);
                NetworkStream stream = client.GetStream();
                stream.ReadTimeout = timeoutMs;
                stream.WriteTimeout = timeoutMs;

                byte[] greeting = new byte[] { 5, 2, 0, 2 };
                stream.Write(greeting, 0, greeting.Length);
                byte[] reply = BridgeNet.ReadExact(stream, 2);
                if (reply[0] != 5)
                    throw new BridgeException("Прокси не поддерживает SOCKS5");
                if (reply[1] == 0xFF)
                    throw new BridgeException("Прокси не принял способ входа");
                if (reply[1] == 2)
                {
                    byte[] auth = BuildAuth(username, password);
                    stream.Write(auth, 0, auth.Length);
                    byte[] authReply = BridgeNet.ReadExact(stream, 2);
                    if (authReply[1] != 0)
                        throw new BridgeException("Неверный логин или пароль прокси");
                }
                else if (reply[1] != 0)
                {
                    throw new BridgeException("Прокси выбрал неподдерживаемый способ входа");
                }

                byte[] address = EncodeAddress(targetHost);
                byte[] connect = new byte[3 + address.Length + 2];
                connect[0] = 5;
                connect[1] = 1;
                connect[2] = 0;
                Array.Copy(address, 0, connect, 3, address.Length);
                connect[connect.Length - 2] = (byte)((targetPort >> 8) & 0xFF);
                connect[connect.Length - 1] = (byte)(targetPort & 0xFF);
                stream.Write(connect, 0, connect.Length);

                byte[] header = BridgeNet.ReadExact(stream, 4);
                if (header[1] != 0)
                    throw new BridgeException("Прокси: ошибка подключения " + header[1]);
                ReadAddress(stream, header[3]);
                return client;
            }
            catch
            {
                if (client != null)
                    client.Close();
                throw;
            }
        }

        private static byte[] EncodeAddress(string host)
        {
            IPAddress address;
            if (IPAddress.TryParse(host, out address))
            {
                byte[] bytes = address.GetAddressBytes();
                byte[] result = new byte[1 + bytes.Length];
                result[0] = address.AddressFamily == AddressFamily.InterNetwork ? (byte)1 : (byte)4;
                Array.Copy(bytes, 0, result, 1, bytes.Length);
                return result;
            }

            byte[] name = Encoding.ASCII.GetBytes(host ?? "");
            if (name.Length == 0 || name.Length > 255)
                throw new BridgeException("Слишком длинное имя хоста");
            byte[] encoded = new byte[2 + name.Length];
            encoded[0] = 3;
            encoded[1] = (byte)name.Length;
            Array.Copy(name, 0, encoded, 2, name.Length);
            return encoded;
        }

        private static void ReadAddress(NetworkStream stream, byte type)
        {
            if (type == 1)
                BridgeNet.ReadExact(stream, 4);
            else if (type == 3)
            {
                byte[] length = BridgeNet.ReadExact(stream, 1);
                BridgeNet.ReadExact(stream, length[0]);
            }
            else if (type == 4)
                BridgeNet.ReadExact(stream, 16);
            else
                throw new BridgeException("Прокси вернул неизвестный тип адреса");
            BridgeNet.ReadExact(stream, 2);
        }
    }

    public static class BridgeNet
    {
        public static TcpClient ConnectTcp(string host, int port, int timeoutMs)
        {
            return ConnectTcp(host, port, timeoutMs, null);
        }

        public static TcpClient ConnectTcp(string host, int port, int timeoutMs, Action<TcpClient> onSocketCreated)
        {
            TcpClient client = new TcpClient();
            try
            {
                if (onSocketCreated != null)
                    onSocketCreated(client);
                IAsyncResult result = client.BeginConnect(host, port, null, null);
                if (!result.AsyncWaitHandle.WaitOne(timeoutMs))
                    throw new BridgeException("Не удалось подключиться к " + host + ":" + port);
                client.EndConnect(result);
                client.NoDelay = true;
                return client;
            }
            catch (BridgeException)
            {
                client.Close();
                throw;
            }
            catch (Exception ex)
            {
                client.Close();
                throw new BridgeException("Не удалось подключиться к " + host + ":" + port, ex);
            }
        }

        public static byte[] ReadExact(NetworkStream stream, int count)
        {
            byte[] buffer = new byte[count];
            int offset = 0;
            while (offset < count)
            {
                int read = stream.Read(buffer, offset, count - offset);
                if (read <= 0)
                    throw new BridgeException("Прокси закрыл соединение");
                offset += read;
            }
            return buffer;
        }
    }
}
