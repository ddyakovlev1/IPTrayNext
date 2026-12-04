using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace IPTray.Security
{
    public sealed class Adapter
    {
        public string Name = "";
        public string Description = "";
        public int IfType;
        public int OperStatus;
        public ulong Luid;
        public uint IfIndex;
        public List<string> Ipv4 = new List<string>();
    }

    public static class Adapters
    {
        [DllImport("iphlpapi.dll")]
        private static extern int ConvertInterfaceIndexToLuid(uint interfaceIndex, out ulong luid);

        private const string ServiceKey = @"SYSTEM\CurrentControlSet\Services\HappService";
        private static readonly string[] TunnelExes =
        {
            "happd.exe",
            @"core\xray.exe",
            @"tun\sing-box.exe",
            @"tun2\tun2proxy-bin.exe",
            @"tun2\udpgw-server.exe"
        };

        public static bool IsTunnelName(string name, string description)
        {
            string text = ((name ?? "") + " " + (description ?? "")).ToLowerInvariant();
            return text.Contains("happ");
        }

        public static List<Adapter> List()
        {
            List<Adapter> result = new List<Adapter>();
            try
            {
                NetworkInterface[] interfaces = NetworkInterface.GetAllNetworkInterfaces();
                for (int i = 0; i < interfaces.Length; i++)
                {
                    NetworkInterface item = interfaces[i];
                    Adapter adapter = new Adapter();
                    adapter.Name = item.Name ?? "";
                    adapter.Description = item.Description ?? "";
                    adapter.IfType = (int)item.NetworkInterfaceType;
                    adapter.OperStatus = item.OperationalStatus == OperationalStatus.Up ? 1 : 2;
                    adapter.IfIndex = ReadIndex(item);
                    if (adapter.IfIndex > 0)
                    {
                        ulong luid;
                        if (ConvertInterfaceIndexToLuid(adapter.IfIndex, out luid) == 0)
                            adapter.Luid = luid;
                    }
                    try
                    {
                        foreach (UnicastIPAddressInformation address in item.GetIPProperties().UnicastAddresses)
                        {
                            if (address.Address.AddressFamily == AddressFamily.InterNetwork)
                                adapter.Ipv4.Add(address.Address.ToString());
                        }
                    }
                    catch
                    {
                    }
                    result.Add(adapter);
                }
            }
            catch
            {
            }
            return result;
        }

        private static uint ReadIndex(NetworkInterface item)
        {
            try
            {
                IPv4InterfaceProperties properties = item.GetIPProperties().GetIPv4Properties();
                if (properties != null)
                    return (uint)properties.Index;
            }
            catch
            {
            }
            try
            {
                IPv6InterfaceProperties properties = item.GetIPProperties().GetIPv6Properties();
                if (properties != null)
                    return (uint)properties.Index;
            }
            catch
            {
            }
            return 0;
        }

        public static ulong? TunnelLuid()
        {
            List<Adapter> adapters = List();
            for (int i = 0; i < adapters.Count; i++)
            {
                Adapter adapter = adapters[i];
                if (adapter.OperStatus == 1 && adapter.Luid != 0 &&
                    IsTunnelName(adapter.Name, adapter.Description))
                    return adapter.Luid;
            }
            return null;
        }

        public static ulong LoopbackLuid()
        {
            List<Adapter> adapters = List();
            for (int i = 0; i < adapters.Count; i++)
            {
                Adapter adapter = adapters[i];
                if (adapter.IfType == (int)NetworkInterfaceType.Loopback || adapter.Name.IndexOf("loopback", StringComparison.OrdinalIgnoreCase) >= 0)
                    return adapter.Luid;
            }
            ulong fallback;
            if (ConvertInterfaceIndexToLuid(1, out fallback) == 0)
                return fallback;
            return 1;
        }

        public static string PhysicalIpv4()
        {
            List<Adapter> adapters = List();
            for (int i = 0; i < adapters.Count; i++)
            {
                Adapter adapter = adapters[i];
                if (adapter.OperStatus != 1)
                    continue;
                if (adapter.IfType == (int)NetworkInterfaceType.Loopback)
                    continue;
                if (IsTunnelName(adapter.Name, adapter.Description))
                    continue;
                if ((adapter.Description ?? "").IndexOf("virtual", StringComparison.OrdinalIgnoreCase) >= 0)
                    continue;
                for (int j = 0; j < adapter.Ipv4.Count; j++)
                {
                    IPAddress address;
                    if (IPAddress.TryParse(adapter.Ipv4[j], out address) && !IPAddress.IsLoopback(address))
                        return adapter.Ipv4[j];
                }
            }
            return null;
        }

        public static string CurrentImagePath()
        {
            try
            {
                return Process.GetCurrentProcess().MainModule.FileName;
            }
            catch
            {
                try { return Environment.GetCommandLineArgs()[0]; }
                catch { return ""; }
            }
        }

        public static List<string> HappPaths()
        {
            List<string> result = new List<string>();
            string directory = null;
            try
            {
                using (RegistryKey key = Registry.LocalMachine.OpenSubKey(ServiceKey))
                {
                    if (key != null)
                    {
                        string image = key.GetValue("ImagePath") as string;
                        if (!string.IsNullOrEmpty(image))
                        {
                            string expanded = Environment.ExpandEnvironmentVariables(image.Trim());
                            if (expanded.StartsWith("\""))
                            {
                                int end = expanded.IndexOf('"', 1);
                                if (end > 0)
                                    expanded = expanded.Substring(1, end - 1);
                            }
                            try { directory = Path.GetDirectoryName(expanded); }
                            catch { directory = null; }
                        }
                    }
                }
            }
            catch
            {
            }
            if (string.IsNullOrEmpty(directory))
            {
                string programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
                directory = Path.Combine(Path.Combine(programFiles, "FlyFrogLLC"), "Happ");
            }
            for (int i = 0; i < TunnelExes.Length; i++)
            {
                string path = Path.Combine(directory, TunnelExes[i]);
                if (File.Exists(path))
                    result.Add(path);
            }
            return result;
        }
    }
}
