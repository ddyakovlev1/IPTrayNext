using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using IPTray.System;

namespace IPTray.Security
{
    public static class KillSwitchSelfTest
    {
        public static int Run()
        {
            string output = Path.Combine(Path.GetTempPath(), "iptray-killswitch-selftest.txt");
            List<string> lines = new List<string>();
            try
            {
                if (!Admin.IsElevated())
                {
                    lines.Add("admin required");
                    return Finish(output, lines, 1);
                }

                ulong? tunnel = Adapters.TunnelLuid();
                string physical = Adapters.PhysicalIpv4();
                lines.Add("tunnel=" + (tunnel.HasValue ? tunnel.Value.ToString() : "none"));
                lines.Add("physical=" + (physical ?? "none"));
                if (!tunnel.HasValue || string.IsNullOrEmpty(physical))
                    return Finish(output, lines, 1);

                KillSwitch killSwitch = new KillSwitch(
                    new WfpEngine(),
                    BuildPlan,
                    Log.Error);
                if (!killSwitch.Enable())
                {
                    lines.Add("enable failed: " + (killSwitch.LastError ?? "unknown"));
                    return Finish(output, lines, 1);
                }

                bool normal;
                bool bound;
                try
                {
                    normal = CanConnect(null);
                    bound = CanConnect(physical);
                    lines.Add("normal=" + normal);
                    lines.Add("bound=" + bound);
                }
                finally
                {
                    killSwitch.Disable();
                }

                bool after = CanConnect(null);
                lines.Add("after=" + after);
                return Finish(output, lines, normal && !bound && after ? 0 : 1);
            }
            catch (Exception ex)
            {
                lines.Add("error: " + ex.Message);
                return Finish(output, lines, 1);
            }
        }

        private static IReadOnlyList<WfpFilterSpec> BuildPlan()
        {
            List<string> apps = Adapters.HappPaths();
            string image = Adapters.CurrentImagePath();
            if (!string.IsNullOrEmpty(image) && !apps.Contains(image))
                apps.Add(image);
            return WfpFilterPlan.Build(Adapters.TunnelLuid() ?? 0, Adapters.LoopbackLuid(), apps);
        }

        private static bool CanConnect(string bindAddress)
        {
            try
            {
                TcpClient client;
                if (string.IsNullOrEmpty(bindAddress))
                {
                    client = new TcpClient();
                }
                else
                {
                    client = new TcpClient(new IPEndPoint(IPAddress.Parse(bindAddress), 0));
                }
                using (client)
                {
                    IAsyncResult result = client.BeginConnect("1.1.1.1", 443, null, null);
                    if (!result.AsyncWaitHandle.WaitOne(3000))
                        return false;
                    client.EndConnect(result);
                    return true;
                }
            }
            catch
            {
                return false;
            }
        }

        private static int Finish(string path, List<string> lines, int code)
        {
            lines.Add("exit=" + code);
            try { File.WriteAllLines(path, lines.ToArray()); }
            catch { }
            return code;
        }
    }
}
