using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using IPTray.Net;
using IPTray.Proxy;
using IPTray.Security;
using IPTray.System;
using IPTray.UI;

namespace IPTray
{
    internal static class Program
    {
        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        [STAThread]
        private static void Main(string[] args)
        {
            try { SetProcessDPIAware(); }
            catch { }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            if (HasArg(args, "--killswitch-selftest"))
            {
                Environment.Exit(KillSwitchSelfTest.Run());
                return;
            }

            if (HasArg(args, "--gallery"))
            {
                Application.Run(new GalleryForm());
                return;
            }

            if (HasArg(args, "--net-demo"))
            {
                RunNetDemo();
                return;
            }

            if (HasArg(args, "--proxy-demo"))
            {
                RunProxyDemo();
                return;
            }

            if (HasArg(args, "--panel-demo"))
            {
                RunPanelDemo();
                return;
            }

            AppPaths paths = AppPaths.Default;
            paths.EnsureDirectories();
            Log.Init(paths.LogPath);
            AppSettings settings = LoadOrImport(paths);

            using (IDisposable guard = SingleInstance.Acquire("IPTrayNext_SingleInstance"))
            {
                if (guard == null)
                    return;
                Application.Run(new AppContext(
                    settings,
                    HasArg(args, "--show-panel"),
                    HasArg(args, "--proxy-window")));
            }
        }

        private static void RunNetDemo()
        {
            string output = Path.Combine(Path.GetTempPath(), "iptray-net-demo.txt");
            try
            {
                IpInfo info = IpClient.Fetch();
                string flag = FlagCache.Fetch(info.CountryCode, Path.Combine(Path.GetTempPath(), "iptray-flags"));
                double? ping = Ping.Measure();
                File.WriteAllText(output,
                    "ip=" + info.Ip + Environment.NewLine +
                    "country=" + info.Country + Environment.NewLine +
                    "city=" + info.City + Environment.NewLine +
                    "tz=" + info.TimeZone + Environment.NewLine +
                    "ping=" + (ping.HasValue ? ping.Value.ToString("0") : "none") + Environment.NewLine +
                    "flag=" + (flag ?? "none") + Environment.NewLine);
            }
            catch (Exception ex)
            {
                File.WriteAllText(output, "error=" + ex.Message + Environment.NewLine);
            }
        }

        private static void RunProxyDemo()
        {
            string output = Path.Combine(Path.GetTempPath(), "iptray-proxy-demo.txt");
            try
            {
                string oldPath = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "IPTray", "settings.json");
                AppSettings settings = SettingsStore.Load(oldPath);
                ProxyConfig config = ProxyConfig.FromSettings(settings.Proxy);
                config.Enabled = true;
                UpstreamTestResult result = ProxyBridge.TestUpstream(config, 20000);
                File.WriteAllText(output, "ok=" + result.Ok + Environment.NewLine + "message=" + result.Message + Environment.NewLine);
            }
            catch (Exception ex)
            {
                File.WriteAllText(output, "error=" + ex.Message + Environment.NewLine);
            }
        }

        private static void RunPanelDemo()
        {
            PanelForm form = new PanelForm();
            AppState state = new AppState();
            state.Ip = new IpInfo
            {
                Ip = "84.32.190.246",
                Country = "Нидерланды",
                CountryCode = "NL",
                City = "Амстердам",
                TimeZone = "Europe/Amsterdam",
                TimeZoneOffset = 7200
            };
            state.Ping = 24;
            state.KillSwitchOn = true;
            state.KillSwitchAvailable = true;
            state.ProxyConfigured = true;
            state.ProxyEnabled = true;
            state.ProxyRunning = true;
            state.LocalPort = 18080;
            state.TimezoneOn = true;
            state.TimezoneAvailable = true;
            state.ZoneReal = "Europe/Moscow";
            state.AutostartOn = true;
            state.AutostartAvailable = true;
            state.FlagPath = FlagCache.Fetch("nl", Path.Combine(Path.GetTempPath(), "iptray-flags"));

            form.Update(state);
            form.FormClosed += delegate { Application.ExitThread(); };
            form.ShowPanel();
            Application.Run(form);
        }

        private static AppSettings LoadOrImport(AppPaths paths)
        {
            if (File.Exists(paths.SettingsPath))
                return SettingsStore.Load(paths.SettingsPath);

            string oldPath = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "IPTray", "settings.json");

            AppSettings settings;
            if (File.Exists(oldPath))
            {
                settings = SettingsStore.ImportLegacy(oldPath);
                SettingsStore.Save(paths.SettingsPath, settings);
                Log.Error("Импортированы настройки IP Tray; kill switch, прокси и часовой пояс выключены");
            }
            else
            {
                settings = new AppSettings();
                SettingsStore.Save(paths.SettingsPath, settings);
            }
            return settings;
        }

        private static bool HasArg(string[] args, string value)
        {
            if (args == null)
                return false;
            for (int i = 0; i < args.Length; i++)
            {
                if (string.Equals(args[i], value, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }
    }
}
