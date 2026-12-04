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

                // Run the checks in a separate, non-permitted process: an
                // in-process check would be allowed by the IPTray app-id permit
                // and could never prove the physical path is blocked.
                string curl = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.System), "curl.exe");
                bool normal;
                bool bound;
                bool after;
                try
                {
                    normal = RunCurl(curl, null) == 0;
                    bound = RunCurl(curl, physical) == 0;
                    lines.Add("normal=" + normal);
                    lines.Add("bound=" + bound);
                }
                finally
                {
                    killSwitch.Disable();
                }

                after = RunCurl(curl, null) == 0;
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

        private static int RunCurl(string curl, string bindAddress)
        {
            try
            {
                if (!File.Exists(curl))
                    return -1;
                string args = "--silent --max-time 5 --output NUL";
                if (!string.IsNullOrEmpty(bindAddress))
                    args += " --interface " + bindAddress;
                args += " https://ipwho.is/?lang=ru";
                global::System.Diagnostics.ProcessStartInfo info = new global::System.Diagnostics.ProcessStartInfo();
                info.FileName = curl;
                info.Arguments = args;
                info.UseShellExecute = false;
                info.CreateNoWindow = true;
                using (global::System.Diagnostics.Process process = global::System.Diagnostics.Process.Start(info))
                {
                    if (process == null)
                        return -1;
                    if (!process.WaitForExit(15000))
                    {
                        try { process.Kill(); }
                        catch { }
                        return -1;
                    }
                    return process.ExitCode;
                }
            }
            catch
            {
                return -1;
            }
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
