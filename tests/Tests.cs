using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using IPTray;
using IPTray.Net;
using IPTray.Proxy;
using IPTray.Security;
using IPTray.System;
using IPTray.UI;
using IPTray.UI.Controls;

namespace IPTray.Tests
{
    public static class Tests
    {
        [Test]
        public static void MenuModel_ReflectsState()
        {
            var items = MenuModel.Build(new AppState { KillSwitchOn = true, ProxyConfigured = false });
            Assert.Equal("Kill switch", items.First(i => i.Action == MenuAction.ToggleKillSwitch).Text);
            Assert.True(items.First(i => i.Action == MenuAction.ToggleKillSwitch).Checked);
            Assert.True(!items.First(i => i.Action == MenuAction.ToggleProxy).Enabled);
        }

        [Test]
        public static void AppPaths_DevNames()
        {
            var p = new AppPaths(@"C:\Temp\IPTrayNext");
            Assert.Equal(@"C:\Temp\IPTrayNext\settings.json", p.SettingsPath);
            Assert.Equal(@"C:\Temp\IPTrayNext\flags", p.FlagsDir);
            Assert.Equal(@"C:\Temp\IPTrayNext\geo\ru.zone", p.GeoPath);
        }

        [Test]
        public static void Settings_Roundtrip()
        {
            string path = Path.Combine(Path.GetTempPath(), "iptray-settings-test.json");
            AppSettings s = new AppSettings { KillSwitch = true };
            s.Proxy.Host = "127.0.0.1";
            s.Proxy.Port = 1080;
            s.Proxy.LocalPort = 18080;
            SettingsStore.Save(path, s);
            AppSettings loaded = SettingsStore.Load(path);
            Assert.True(loaded.KillSwitch);
            Assert.Equal("127.0.0.1", loaded.Proxy.Host);
            Assert.Equal(18080, loaded.Proxy.LocalPort);
            Assert.True(!File.Exists(path + ".tmp"));
        }

        [Test]
        public static void Settings_ReadsOldFormat()
        {
            string path = Path.Combine(Path.GetTempPath(), "iptray-old-test.json");
            File.WriteAllText(path, "{\"kill_switch\": true}");
            AppSettings loaded = SettingsStore.Load(path);
            Assert.True(loaded.KillSwitch);
            Assert.Equal(18080, loaded.Proxy.LocalPort);
        }

        [Test]
        public static void Settings_CorruptFile_ReturnsDefaults()
        {
            string path = Path.Combine(Path.GetTempPath(), "iptray-corrupt-test.json");
            File.WriteAllText(path, "{not json");
            AppSettings loaded = SettingsStore.Load(path);
            Assert.True(!loaded.KillSwitch);
        }

        [Test]
        public static void Log_Rotates()
        {
            string path = Path.Combine(Path.GetTempPath(), "iptray-log-test.log");
            if (File.Exists(path)) File.Delete(path);
            if (File.Exists(path + ".1")) File.Delete(path + ".1");
            Log.Init(path, 100, 1);
            Log.Error(new string('x', 80));
            Log.Error(new string('y', 80));
            Assert.True(File.Exists(path + ".1"));
        }

        [Test]
        public static void Settings_ImportLegacy_DisablesDangerous()
        {
            string path = Path.Combine(Path.GetTempPath(), "iptray-legacy-test.json");
            AppSettings old = new AppSettings { KillSwitch = true };
            old.Proxy.Host = "example.com";
            old.Proxy.Port = 1080;
            old.Proxy.Enabled = true;
            old.Timezone.Enabled = true;
            SettingsStore.Save(path, old);
            AppSettings imported = SettingsStore.ImportLegacy(path);
            Assert.True(!imported.KillSwitch);
            Assert.True(!imported.Proxy.Enabled);
            Assert.True(!imported.Timezone.Enabled);
            Assert.True(!imported.Timezone.Owned);
            Assert.Equal("example.com", imported.Proxy.Host);
        }

        [Test]
        public static void IpClient_Parse_RejectsMissingIp()
        {
            Assert.Throws<GeoException>(delegate { IpClient.Parse("{\"success\":true}"); });
        }

        [Test]
        public static void IpClient_Parse_ReadsTimezone()
        {
            IpInfo info = IpClient.Parse("{\"success\":true,\"ip\":\"1.2.3.4\",\"country\":\"США\",\"country_code\":\"us\",\"city\":\"Нью-Йорк\",\"timezone\":{\"id\":\"America/New_York\",\"offset\":-18000}}");
            Assert.Equal("1.2.3.4", info.Ip);
            Assert.Equal("US", info.CountryCode);
            Assert.Equal("America/New_York", info.TimeZone);
            Assert.Equal(-18000, info.TimeZoneOffset);
        }

        [Test]
        public static void Ping_ParsesRussianAndEnglish()
        {
            Assert.Equal(24.0, Ping.Parse("Ответ от 1.1.1.1: время=24мс") ?? -1.0);
            Assert.Equal(1.0, Ping.Parse("Reply from 1.1.1.1: time<1ms") ?? -1.0);
            Assert.True(Ping.Parse("Превышен интервал ожидания") == null);
        }

        [Test]
        public static void GeoList_ContainsV4AndV6()
        {
            GeoList geo = GeoList.Parse("5.8.0.0/16\n2a00:1fa0::/32\n");
            Assert.True(geo.Contains(IPAddress.Parse("5.8.1.1")));
            Assert.True(!geo.Contains(IPAddress.Parse("8.8.8.8")));
            Assert.True(geo.Contains(IPAddress.Parse("2a00:1fa0::1")));
        }

        [Test]
        public static void FlagCache_ValidCode()
        {
            Assert.True(FlagCache.ValidCode("gb"));
            Assert.True(!FlagCache.ValidCode("g"));
            Assert.True(!FlagCache.ValidCode("../x"));
        }

        [Test]
        public static void PanelText_Ping_Thresholds()
        {
            Assert.Equal("24 мс", PanelText.Ping(24).Text);
            Assert.Equal(Tone.Success, PanelText.Ping(24).Tone);
            Assert.Equal("90 мс", PanelText.Ping(90).Text);
            Assert.Equal(Tone.Warning, PanelText.Ping(90).Tone);
            Assert.Equal("140 мс", PanelText.Ping(140).Text);
            Assert.Equal(Tone.Danger, PanelText.Ping(140).Tone);
            Assert.Equal("нет ответа", PanelText.Ping(null).Text);
            Assert.Equal(Tone.Danger, PanelText.Ping(null).Tone);
        }

        [Test]
        public static void PanelText_Proxy_NoTunnel()
        {
            PanelTextResult t = PanelText.Proxy(new ProxyView { Configured = true, Enabled = true, Blocked = true, LocalPort = 18080 });
            Assert.Equal("Остановлен: нет туннеля Happ", t.Text);
            Assert.Equal(Tone.Warning, t.Tone);
        }

        [Test]
        public static void PanelText_Zone_Formats()
        {
            ZoneText z = PanelText.Zone("America/Denver", null, DateTime.UtcNow, "Europe/Moscow");
            Assert.True(z.Ip.StartsWith("America/Denver · "));
            Assert.True(z.Real.StartsWith("Europe/Moscow · "));
        }

        [Test]
        public static void PanelText_ErrorState()
        {
            Assert.Equal("Не удалось получить IP", PanelText.ErrorState().Text);
            Assert.Equal(Tone.Danger, PanelText.ErrorState().Tone);
        }

        [Test]
        public static void AppController_RefreshAll_SetsIpAndPing()
        {
            FakeIpClient ip = new FakeIpClient(new IpInfo { Ip = "1.2.3.4", Country = "США", CountryCode = "US", City = "Нью-Йорк" });
            FakePing ping = new FakePing(24);
            AppController c = new AppController(ip, ping, new FakePanel(), new FakeTray(), delegate { return null; });
            c.RefreshAll();
            c.WaitForIdle(2000);
            Assert.Equal("1.2.3.4", c.State.Ip.Ip);
            Assert.Equal(24.0, c.State.Ping ?? -1.0);
        }

        [Test]
        public static void AppController_RefreshPing_DoesNotFetchIp()
        {
            FakeIpClient ip = new FakeIpClient(new IpInfo { Ip = "1.2.3.4" });
            FakePing ping = new FakePing(24);
            AppController c = new AppController(ip, ping, new FakePanel(), new FakeTray(), delegate { return null; });
            c.RefreshPing();
            c.WaitForIdle(2000);
            Assert.Equal(1, ping.Calls);
            Assert.Equal(0, ip.Calls);
        }

        [Test]
        public static void AppController_IpError_KeepsErrorState()
        {
            FakeIpClient ip = new FakeIpClient(new GeoException("нет сети"));
            AppController c = new AppController(ip, new FakePing(null), new FakePanel(), new FakeTray(), delegate { return null; });
            c.RefreshAll();
            c.WaitForIdle(2000);
            Assert.True(c.State.IpError.Length > 0);
            Assert.True(c.State.Ping == null);
        }

        [Test]
        public static void AppController_Start_RefreshesOnce()
        {
            FakeIpClient ip = new FakeIpClient(new IpInfo { Ip = "1.2.3.4" });
            FakePing ping = new FakePing(24);
            AppController c = new AppController(ip, ping, new FakePanel(), new FakeTray(), delegate { return null; });
            c.Start();
            c.WaitForIdle(2000);
            Assert.Equal(1, ip.Calls);
            Assert.Equal(1, ping.Calls);
            c.Dispose();
        }

        [Test]
        public static void AppController_NetworkChanged_DoesNotFetch()
        {
            FakeIpClient ip = new FakeIpClient(new IpInfo { Ip = "1.2.3.4" });
            FakePing ping = new FakePing(24);
            AppController c = new AppController(ip, ping, new FakePanel(), new FakeTray(), delegate { return null; });
            int changed = 0;
            c.NetworkChanged += delegate { changed++; };
            c.OnNetworkChanged();
            c.WaitForIdle(200);
            Assert.Equal(0, ip.Calls);
            Assert.Equal(0, ping.Calls);
            Assert.Equal(1, changed);
            c.Dispose();
        }

        [Test]
        public static void AppController_TrayWarning_FollowsProxyState()
        {
            FakeTray tray = new FakeTray();
            AppController c = new AppController(
                new FakeIpClient(new IpInfo { Ip = "1.2.3.4", Country = "США", CountryCode = "US" }),
                new FakePing(24), new FakePanel(), tray, delegate { return null; });
            c.State.TimezoneOn = true;
            c.RefreshTrayIcon();
            Assert.True(tray.LastTooltip.Contains("прокси выключен"));
            Assert.True(ReferenceEquals(tray.LastIcon, Theme.WarningIcon()));
            c.RefreshAll();
            c.WaitForIdle(2000);
            WaitUntil(delegate { return tray.LastTooltip.Contains("1.2.3.4"); }, 2000);
            Assert.True(tray.LastTooltip.Contains("прокси выключен"));
            Assert.True(ReferenceEquals(tray.LastIcon, Theme.WarningIcon()));
            int icons = tray.IconSets;
            c.State.ProxyEnabled = true;
            c.RefreshTrayIcon();
            Assert.True(!tray.LastTooltip.Contains("прокси выключен"));
            Assert.True(!ReferenceEquals(tray.LastIcon, Theme.WarningIcon()));
            Assert.True(tray.IconSets > icons);
            int settled = tray.IconSets;
            c.RefreshTrayIcon();
            Assert.Equal(settled, tray.IconSets);
            c.Dispose();
        }

        [Test]
        public static void AppController_TrayWarning_FollowsTimezoneState()
        {
            FakeTray tray = new FakeTray();
            AppController c = new AppController(
                new FakeIpClient(new IpInfo { Ip = "1.2.3.4" }),
                new FakePing(24), new FakePanel(), tray, delegate { return null; });
            c.State.ProxyEnabled = true;
            c.State.TimezoneOn = false;
            c.RefreshTrayIcon();
            Assert.True(ReferenceEquals(tray.LastIcon, Theme.WarningIcon()));
            Assert.True(tray.LastTooltip.Contains("время по прокси выключено"));
            int icons = tray.IconSets;
            c.State.TimezoneOn = true;
            c.RefreshTrayIcon();
            Assert.True(!ReferenceEquals(tray.LastIcon, Theme.WarningIcon()));
            Assert.True(!tray.LastTooltip.Contains("выключено"));
            Assert.True(tray.IconSets > icons);
            c.Dispose();
        }

        [Test]
        public static void AppController_TrayWarning_BothOffMessage()
        {
            FakeTray tray = new FakeTray();
            AppController c = new AppController(
                new FakeIpClient(new IpInfo()),
                new FakePing(null), new FakePanel(), tray, delegate { return null; });
            c.State.ProxyEnabled = false;
            c.State.TimezoneOn = false;
            c.RefreshTrayIcon();
            Assert.Equal("IP Tray Next · прокси и время выключены", tray.LastTooltip);
            Assert.True(ReferenceEquals(tray.LastIcon, Theme.WarningIcon()));
            c.Dispose();
        }

        [Test]
        public static void AppController_TrayWarning_NoIp()
        {
            FakeTray tray = new FakeTray();
            AppController c = new AppController(
                new FakeIpClient(new GeoException("нет сети")),
                new FakePing(null), new FakePanel(), tray, delegate { return null; });
            c.State.TimezoneOn = true;
            c.RefreshAll();
            c.WaitForIdle(2000);
            WaitUntil(delegate { return tray.LastTooltip.Length > 0; }, 2000);
            Assert.Equal("IP Tray Next · прокси выключен", tray.LastTooltip);
            c.Dispose();
        }

        [Test]
        public static void AppController_TrayWarning_EmptyIpHasNoDanglingSeparator()
        {
            FakeTray tray = new FakeTray();
            AppController c = new AppController(
                new FakeIpClient(new IpInfo()),
                new FakePing(null), new FakePanel(), tray, delegate { return null; });
            c.State.TimezoneOn = true;
            c.RefreshAll();
            c.WaitForIdle(2000);
            WaitUntil(delegate { return tray.LastTooltip.Length > 0; }, 2000);
            Assert.Equal("IP Tray Next · прокси выключен", tray.LastTooltip);
            c.Dispose();
        }

        [Test]
        public static void AppController_TrayWarning_LongIpFitsTooltip()
        {
            FakeTray tray = new FakeTray();
            AppController c = new AppController(
                new FakeIpClient(new IpInfo { Ip = "2001:0db8:85a3:0000:0000:8a2e:0370:7334" }),
                new FakePing(24), new FakePanel(), tray, delegate { return null; });
            c.State.TimezoneOn = true;
            c.RefreshAll();
            c.WaitForIdle(2000);
            WaitUntil(delegate { return tray.LastTooltip.Contains("прокси выключен"); }, 2000);
            Assert.True(tray.LastTooltip.Length <= 63, "tooltip length " + tray.LastTooltip.Length);
            c.Dispose();
        }

        [Test]
        public static void AppController_TrayWarning_UsesFullWarningIcon()
        {
            FakeTray tray = new FakeTray();
            AppController c = new AppController(
                new FakeIpClient(new IpInfo { Ip = "1.2.3.4" }),
                new FakePing(24), new FakePanel(), tray, delegate { return null; });
            c.State.TimezoneOn = true;
            c.RefreshAll();
            c.WaitForIdle(2000);
            WaitUntil(delegate { return tray.LastIcon != null; }, 2000);
            Assert.True(ReferenceEquals(tray.LastIcon, Theme.WarningIcon()));
            using (Bitmap icon = tray.LastIcon.ToBitmap())
                Assert.True(CountRed(icon) > 500, "full warning icon");
            c.Dispose();
        }

        private static void WaitUntil(Func<bool> condition, int timeoutMs)
        {
            DateTime end = DateTime.UtcNow.AddMilliseconds(timeoutMs);
            while (!condition() && DateTime.UtcNow < end)
                Thread.Sleep(10);
            Assert.True(condition(), "condition timed out");
        }

        [Test]
        public static void PanelForm_RefreshButton_RaisesRefreshAllOnce()
        {
            using (PanelForm form = new PanelForm())
            {
                int count = 0;
                form.RefreshAll += delegate { count++; };
                ApricotButton button = (ApricotButton)typeof(PanelForm)
                    .GetField("_refresh", global::System.Reflection.BindingFlags.NonPublic | global::System.Reflection.BindingFlags.Instance)
                    .GetValue(form);
                typeof(ApricotButton)
                    .GetMethod("OnClick", global::System.Reflection.BindingFlags.NonPublic | global::System.Reflection.BindingFlags.Instance)
                    .Invoke(button, new object[] { EventArgs.Empty });
                Assert.Equal(1, count);
            }
        }

        [Test]
        public static void PanelForm_ShowDoesNotRaiseRefreshAll()
        {
            using (PanelForm form = new PanelForm())
            {
                int count = 0;
                form.RefreshAll += delegate { count++; };
                form.ShowPanel();
                form.HidePanel();
                Assert.Equal(0, count);
            }
        }

        [Test]
        public static void Wfp_StructSizes_MatchWindows()
        {
            Assert.Equal(200, WfpLayout.FilterSize);
            Assert.Equal(40, WfpLayout.ConditionSize);
            Assert.Equal(20, WfpLayout.ActionSize);
            Assert.Equal(72, WfpLayout.SubLayerSize);
            Assert.Equal(72, WfpLayout.SessionSize);
        }

        [Test]
        public static void KillSwitch_EnableFailure_StaysOff()
        {
            KillSwitch ks = new KillSwitch(new ThrowingEngine(), delegate { return new WfpFilterSpec[0]; }, null);
            Assert.True(!ks.Enable());
            Assert.True(!ks.IsOn);
            Assert.True(ks.LastError != null);
        }

        [Test]
        public static void Adapters_FindsHappTunnel()
        {
            Assert.True(Adapters.IsTunnelName("happ-xray", "Happ Tunnel"));
            Assert.True(!Adapters.IsTunnelName("Wi-Fi", "Intel Wi-Fi"));
        }

        [Test]
        public static void WfpPlan_HasBlockAndPermits()
        {
            IReadOnlyList<WfpFilterSpec> plan = WfpFilterPlan.Build(100, 1, new[] { @"C:\Happ\happd.exe" });
            Assert.True(plan.Any(f => f.Block && f.Weight == 0x1000));
            Assert.True(plan.Any(f => !f.Block && f.Weight == 0x2000));
            Assert.True(plan.Count >= 4);
        }

        [Test]
        public static void Proxy_Parse_UserPassAtHost()
        {
            ProxyConfig p = ProxyConfig.Parse("user:pass@example.com:1080");
            Assert.Equal("socks5", p.Type);
            Assert.Equal("example.com", p.Host);
            Assert.Equal(1080, p.Port);
            Assert.Equal("user", p.Username);
            Assert.Equal("pass", p.Password);
        }

        [Test]
        public static void Proxy_Parse_RejectsBadPort()
        {
            Assert.Throws<FormatException>(delegate { ProxyConfig.Parse("host:70000"); });
        }

        [Test]
        public static void Dpapi_Roundtrip()
        {
            string enc = Dpapi.Protect("secret");
            Assert.Equal("secret", Dpapi.Unprotect(enc));
        }

        [Test]
        public static void SystemProxy_ApplyAndRestore()
        {
            FakeRegistryStore store = new FakeRegistryStore();
            SystemProxy sp = new SystemProxy(store);
            Assert.True(sp.Apply(18080));
            Assert.Equal(1, store.Read("ProxyEnable"));
            Assert.Equal("127.0.0.1:18080", store.Read("ProxyServer"));
            sp.Restore();
            Assert.Equal(0, store.Read("ProxyEnable"));
        }

        [Test]
        public static void SystemProxy_DoesNotClobberUserChanges()
        {
            FakeRegistryStore store = new FakeRegistryStore();
            SystemProxy sp = new SystemProxy(store);
            sp.Apply(18080);
            store.Write("ProxyServer", "other:3128");
            sp.Restore();
            Assert.Equal("other:3128", store.Read("ProxyServer"));
        }

        [Test]
        public static void SystemProxy_Recover_RestoresOwned()
        {
            FakeRegistryStore store = new FakeRegistryStore();
            SystemProxy sp = new SystemProxy(store);
            sp.Apply(18080);
            SystemProxy next = new SystemProxy(store);
            next.Owned = true;
            next.Backup = sp.Backup;
            next.Recover();
            Assert.Equal(0, store.Read("ProxyEnable"));
        }

        [Test]
        public static void ProxyConfig_FromSettings_Decrypts()
        {
            ProxySettings settings = new ProxySettings
            {
                Host = "example.com",
                Port = 1080,
                PasswordEnc = Dpapi.Protect("secret")
            };
            ProxyConfig cfg = ProxyConfig.FromSettings(settings);
            Assert.Equal("secret", cfg.Password);
            Assert.Equal("example.com", cfg.Host);
        }

        [Test]
        public static void ProxyRoute_NormalizesHost()
        {
            Assert.Equal("example.com", ProxyRoutes.NormalizeHost(" Example.COM. "));
            Assert.Equal("", ProxyRoutes.NormalizeHost("  "));
        }

        [Test]
        public static void ProxyRoute_ParsesValues()
        {
            ProxyRoute route;
            Assert.True(ProxyRoutes.TryParse("VPN", out route));
            Assert.Equal(ProxyRoute.Vpn, route);
            Assert.True(ProxyRoutes.TryParse("proxy", out route));
            Assert.Equal(ProxyRoute.Proxy, route);
            Assert.True(!ProxyRoutes.TryParse("direct", out route));
        }

        [Test]
        public static void ProxyRoute_RecognizesInternalHosts()
        {
            Assert.True(ProxyRoutes.IsInternalHost("ipwho.is"));
            Assert.True(ProxyRoutes.IsInternalHost("flagcdn.com"));
            Assert.True(ProxyRoutes.IsInternalHost("api.ipwho.is"));
            Assert.True(!ProxyRoutes.IsInternalHost("example.com"));
        }

        [Test]
        public static void Settings_RoutesRoundtrip()
        {
            string path = Path.Combine(Path.GetTempPath(), "iptray-routes-test.json");
            AppSettings s = new AppSettings();
            s.Proxy.Routes[" YouTube.com. "] = ProxyRoutes.VpnValue;
            SettingsStore.Save(path, s);
            AppSettings loaded = SettingsStore.Load(path);
            Assert.Equal(1, loaded.Proxy.Routes.Count);
            Assert.Equal(ProxyRoutes.VpnValue, loaded.Proxy.Routes["youtube.com"]);
        }

        [Test]
        public static void Settings_LegacyProxyWithoutRoutesLoadsEmptyMap()
        {
            string path = Path.Combine(Path.GetTempPath(), "iptray-legacy-proxy-routes-test.json");
            File.WriteAllText(path,
                "{\"proxy\":{\"enabled\":true,\"type\":\"http\",\"host\":\"legacy.example\",\"port\":8080}}");
            AppSettings loaded = SettingsStore.Load(path);
            Assert.Equal("legacy.example", loaded.Proxy.Host);
            Assert.Equal(0, loaded.Proxy.Routes.Count);
        }

        [Test]
        public static void Settings_RoutesIgnoreUnknownValue()
        {
            string path = Path.Combine(Path.GetTempPath(), "iptray-routes-invalid-test.json");
            File.WriteAllText(path, "{\"proxy\":{\"routes\":{\"a.com\":\"bogus\",\"b.com\":\"vpn\"}}}");
            AppSettings loaded = SettingsStore.Load(path);
            Assert.Equal(1, loaded.Proxy.Routes.Count);
            Assert.Equal(ProxyRoutes.VpnValue, loaded.Proxy.Routes["b.com"]);
        }

        [Test]
        public static void Settings_CloneCopiesRoutes()
        {
            AppSettings s = new AppSettings();
            s.Proxy.Routes["a.com"] = ProxyRoutes.VpnValue;
            AppSettings copy = s.Clone();
            copy.Proxy.Routes["a.com"] = ProxyRoutes.ProxyValue;
            Assert.Equal(ProxyRoutes.VpnValue, s.Proxy.Routes["a.com"]);
        }

        [Test]
        public static void ProxyConfig_RoutesRoundtrip()
        {
            ProxySettings settings = new ProxySettings();
            settings.Routes["youtube.com"] = ProxyRoutes.VpnValue;
            ProxyConfig config = ProxyConfig.FromSettings(settings);
            Assert.Equal(ProxyRoutes.VpnValue, config.Routes["youtube.com"]);
            ProxySettings saved = config.ToSettings();
            Assert.Equal(ProxyRoutes.VpnValue, saved.Routes["youtube.com"]);
        }

        [Test]
        public static void ProxyRequest_ParsesConnect()
        {
            ProxyRequest r = ProxyRequest.Parse("CONNECT example.com:443 HTTP/1.1", "");
            Assert.True(r.IsConnect);
            Assert.Equal("example.com", r.Host);
            Assert.Equal(443, r.Port);
        }

        [Test]
        public static void ProxyRequest_ParsesAbsoluteUri()
        {
            ProxyRequest r = ProxyRequest.Parse("GET http://example.com/a HTTP/1.1", "");
            Assert.Equal("example.com", r.Host);
            Assert.Equal(80, r.Port);
            Assert.Equal("/a", r.AbsoluteUri);
        }

        [Test]
        public static void Socks5_AuthBytes()
        {
            byte[] b = Socks5Client.BuildAuth("u", "p");
            Assert.Equal(5, b.Length);
            Assert.Equal(1, (int)b[0]);
            Assert.Equal(1, (int)b[1]);
            Assert.Equal((byte)'u', b[2]);
            Assert.Equal(1, (int)b[3]);
            Assert.Equal((byte)'p', b[4]);
        }

        [Test]
        public static void Bridge_RelaysConnectThroughLocalUpstream()
        {
            using (EchoUpstream upstream = new EchoUpstream())
            using (ProxyBridge bridge = new ProxyBridge())
            {
                bridge.Start(new ProxyConfig { Type = "http", Host = "127.0.0.1", Port = upstream.Port, LocalPort = 0 });
                using (TcpClient client = new TcpClient("127.0.0.1", bridge.Port))
                {
                    NetworkStream stream = client.GetStream();
                    WriteAscii(stream, "CONNECT example.com:443 HTTP/1.1\r\nHost: example.com:443\r\n\r\n");
                    Assert.True(ReadAscii(stream).Contains("200"));
                    WriteAscii(stream, "ping");
                    Assert.Equal("ping", ReadAscii(stream));
                }
            }
        }

        [Test]
        public static void Bridge_TunnelGone_Returns502()
        {
            using (EchoUpstream upstream = new EchoUpstream())
            using (ProxyBridge bridge = new ProxyBridge())
            {
                bridge.Start(new ProxyConfig { Type = "http", Host = "127.0.0.1", Port = upstream.Port, LocalPort = 0 });
                bridge.SetTunnelCheck(delegate { return false; });
                using (TcpClient client = new TcpClient("127.0.0.1", bridge.Port))
                {
                    WriteAscii(client.GetStream(), "CONNECT example.com:443 HTTP/1.1\r\nHost: example.com:443\r\n\r\n");
                    Assert.True(ReadAscii(client.GetStream()).Contains("502"));
                }
            }
        }

        [Test]
        public static void Bridge_StopRestart_RejectsLateClient()
        {
            using (MultiEchoUpstream upstream = new MultiEchoUpstream())
            using (ProxyBridge bridge = new ProxyBridge())
            using (ManualResetEvent checkEntered = new ManualResetEvent(false))
            using (ManualResetEvent continueCheck = new ManualResetEvent(false))
            {
                ProxyConfig config = new ProxyConfig
                {
                    Type = "http",
                    Host = "127.0.0.1",
                    Port = upstream.Port,
                    LocalPort = 0
                };
                bridge.Start(config);
                bridge.SetTunnelCheck(delegate
                {
                    checkEntered.Set();
                    continueCheck.WaitOne(5000);
                    return true;
                });

                using (TcpClient oldClient = new TcpClient("127.0.0.1", bridge.Port))
                {
                    NetworkStream oldStream = oldClient.GetStream();
                    oldStream.ReadTimeout = 2000;
                    WriteAscii(oldStream, "CONNECT stale.example:443 HTTP/1.1\r\nHost: stale.example:443\r\n\r\n");
                    try
                    {
                        Assert.True(checkEntered.WaitOne(2000), "Request did not reach the pre-registration barrier");
                        bridge.Stop();
                        bridge.Start(config);
                    }
                    finally
                    {
                        continueCheck.Set();
                    }

                    byte[] response = new byte[256];
                    int read = 0;
                    try
                    {
                        read = oldStream.Read(response, 0, response.Length);
                    }
                    catch (IOException)
                    {
                    }
                    Assert.Equal(0, read);
                    Assert.Equal(0, bridge.ConnectionsSnapshot().Groups.Count);
                }
            }
        }

        [Test]
        public static void Bridge_SetRoute_ClosesHandshakeInProgress()
        {
            using (SilentHttpUpstream upstream = new SilentHttpUpstream())
            using (ProxyBridge bridge = new ProxyBridge())
            {
                bridge.Start(new ProxyConfig
                {
                    Type = "http",
                    Host = "127.0.0.1",
                    Port = upstream.Port,
                    LocalPort = 0
                });
                using (TcpClient client = new TcpClient("127.0.0.1", bridge.Port))
                {
                    WriteAscii(client.GetStream(),
                        "CONNECT slow.example:443 HTTP/1.1\r\nHost: slow.example:443\r\n\r\n");
                    WaitForSnapshot(bridge, delegate(ProxyConnectionsSnapshot snapshot)
                    {
                        return snapshot.Groups.Count == 1 && snapshot.Groups[0].Host == "slow.example";
                    });
                    Assert.True(upstream.WaitForConnection(2000), "Upstream did not accept the CONNECT handshake");

                    DateTime started = DateTime.UtcNow;
                    bridge.SetRoute("slow.example", ProxyRoute.Vpn);
                    WaitForSnapshot(bridge, delegate(ProxyConnectionsSnapshot snapshot)
                    {
                        return snapshot.Groups.Count == 0;
                    }, 1000);
                    Assert.True(DateTime.UtcNow - started < TimeSpan.FromSeconds(2),
                        "Policy close waited for the upstream handshake timeout");
                }
            }
        }

        [Test]
        public static void Bridge_Snapshot_GroupsByHost()
        {
            using (MultiEchoUpstream upstream = new MultiEchoUpstream())
            using (ProxyBridge bridge = new ProxyBridge())
            {
                bridge.Start(new ProxyConfig { Type = "http", Host = "127.0.0.1", Port = upstream.Port, LocalPort = 0 });
                using (TcpClient a = new TcpClient("127.0.0.1", bridge.Port))
                using (TcpClient b = new TcpClient("127.0.0.1", bridge.Port))
                {
                    WriteAscii(a.GetStream(), "CONNECT Example.COM:443 HTTP/1.1\r\nHost: Example.COM:443\r\n\r\n");
                    WriteAscii(b.GetStream(), "CONNECT example.com:443 HTTP/1.1\r\nHost: example.com:443\r\n\r\n");
                    Assert.True(ReadAscii(a.GetStream()).Contains("200"));
                    Assert.True(ReadAscii(b.GetStream()).Contains("200"));

                    ProxyConnectionsSnapshot snapshot = WaitForSnapshot(
                        bridge, s => s.Groups.Count == 1 && s.Groups[0].Connections == 2);
                    Assert.Equal("example.com", snapshot.Groups[0].Host);
                    Assert.Equal(2, snapshot.Groups[0].Connections);
                    Assert.Equal(2, bridge.Status().Connections);
                }
            }
        }

        [Test]
        public static void Bridge_Snapshot_ExcludesInternalHosts()
        {
            using (EchoUpstream upstream = new EchoUpstream())
            using (ProxyBridge bridge = new ProxyBridge())
            {
                bridge.Start(new ProxyConfig { Type = "http", Host = "127.0.0.1", Port = upstream.Port, LocalPort = 0 });
                using (TcpClient client = new TcpClient("127.0.0.1", bridge.Port))
                {
                    WriteAscii(client.GetStream(), "CONNECT ipwho.is:443 HTTP/1.1\r\nHost: ipwho.is:443\r\n\r\n");
                    Assert.True(ReadAscii(client.GetStream()).Contains("200"));
                    Thread.Sleep(100);
                    Assert.Equal(0, bridge.ConnectionsSnapshot().Groups.Count);
                    Assert.Equal(0, bridge.Status().Connections);
                }
            }
        }

        [Test]
        public static void Bridge_InvalidHandshake_NotCounted()
        {
            using (ProxyBridge bridge = new ProxyBridge())
            {
                bridge.Start(new ProxyConfig { Type = "http", Host = "127.0.0.1", Port = 1, LocalPort = 0 });
                using (TcpClient client = new TcpClient("127.0.0.1", bridge.Port))
                {
                    WriteAscii(client.GetStream(), "NOT-HTTP\r\n\r\n");
                    Thread.Sleep(100);
                    Assert.Equal(0, bridge.Status().Connections);
                }
            }
        }

        [Test]
        public static void Bridge_EmptyConnectHost_NotRegistered()
        {
            using (RecordingUpstream upstream = new RecordingUpstream())
            using (ProxyBridge bridge = new ProxyBridge())
            {
                bridge.Start(new ProxyConfig
                {
                    Type = "http",
                    Host = "127.0.0.1",
                    Port = upstream.Port,
                    LocalPort = 0
                });
                using (TcpClient client = new TcpClient("127.0.0.1", bridge.Port))
                {
                    WriteAscii(client.GetStream(), "CONNECT :443 HTTP/1.1\r\nHost: :443\r\n\r\n");
                    Assert.True(ReadAscii(client.GetStream()).Contains("502"));
                    Assert.Equal(0, bridge.ConnectionsSnapshot().Groups.Count);
                    Assert.Equal(0, upstream.Connections);
                }
            }
        }

        [Test]
        public static void Bridge_SetRoute_ClosesGroupAndUsesNewRoute()
        {
            using (RawEchoServer target = new RawEchoServer())
            using (RecordingUpstream upstream = new RecordingUpstream())
            using (ProxyBridge bridge = new ProxyBridge())
            {
                bridge.Start(new ProxyConfig { Type = "http", Host = "127.0.0.1", Port = upstream.Port, LocalPort = 0 });

                using (TcpClient first = new TcpClient("127.0.0.1", bridge.Port))
                {
                    WriteAscii(first.GetStream(), "CONNECT 127.0.0.1:" + target.Port + " HTTP/1.1\r\nHost: 127.0.0.1\r\n\r\n");
                    Assert.True(ReadAscii(first.GetStream()).Contains("200"));
                    Assert.Equal(1, upstream.Connections);
                    Assert.Equal(0, target.Connections);

                    bridge.SetRoute("127.0.0.1", ProxyRoute.Vpn);
                    WaitForSnapshot(bridge, s => s.Groups.Count == 0);
                }

                using (TcpClient second = new TcpClient("127.0.0.1", bridge.Port))
                {
                    WriteAscii(second.GetStream(), "CONNECT 127.0.0.1:" + target.Port + " HTTP/1.1\r\nHost: 127.0.0.1\r\n\r\n");
                    Assert.True(ReadAscii(second.GetStream()).Contains("200"));
                    WaitForCondition(delegate { return target.Connections == 1; });
                    Assert.Equal(1, upstream.Connections);
                    bridge.ResetRoute("127.0.0.1");
                    WaitForSnapshot(bridge, s => s.Groups.Count == 0);
                }

                using (TcpClient third = new TcpClient("127.0.0.1", bridge.Port))
                {
                    WriteAscii(third.GetStream(), "CONNECT 127.0.0.1:" + target.Port + " HTTP/1.1\r\nHost: 127.0.0.1\r\n\r\n");
                    Assert.True(ReadAscii(third.GetStream()).Contains("200"));
                    Assert.Equal(2, upstream.Connections);
                }
            }
        }

        [Test]
        public static void Bridge_SetRoute_LeavesOtherGroups()
        {
            using (MultiEchoUpstream upstream = new MultiEchoUpstream())
            using (ProxyBridge bridge = new ProxyBridge())
            {
                bridge.Start(new ProxyConfig { Type = "http", Host = "127.0.0.1", Port = upstream.Port, LocalPort = 0 });
                using (TcpClient first = new TcpClient("127.0.0.1", bridge.Port))
                using (TcpClient second = new TcpClient("127.0.0.1", bridge.Port))
                {
                    WriteAscii(first.GetStream(), "CONNECT 127.0.0.1:443 HTTP/1.1\r\nHost: 127.0.0.1\r\n\r\n");
                    WriteAscii(second.GetStream(), "CONNECT 127.0.0.2:443 HTTP/1.1\r\nHost: 127.0.0.2\r\n\r\n");
                    Assert.True(ReadAscii(first.GetStream()).Contains("200"));
                    Assert.True(ReadAscii(second.GetStream()).Contains("200"));
                    WaitForSnapshot(bridge, s => s.Groups.Count == 2);

                    bridge.SetRoute("127.0.0.1", ProxyRoute.Vpn);
                    WaitForSnapshot(bridge, s => s.Groups.Count == 1 && s.Groups[0].Host == "127.0.0.2");
                }
            }
        }

        [Test]
        public static void Bridge_Snapshot_IncludesRulesExcludingInternal()
        {
            using (ProxyBridge bridge = new ProxyBridge())
            {
                bridge.SetRoute("example.com", ProxyRoute.Vpn);
                bridge.SetRoute("ipwho.is", ProxyRoute.Vpn);
                ProxyConnectionsSnapshot snapshot = bridge.ConnectionsSnapshot();
                Assert.Equal(1, snapshot.RuleCount);
                Assert.True(snapshot.Rules.ContainsKey("example.com"));
                Assert.True(!snapshot.Rules.ContainsKey("ipwho.is"));
            }
        }

        [Test]
        public static void Bridge_ResetRoutes_ClearsRules()
        {
            using (MultiEchoUpstream upstream = new MultiEchoUpstream())
            using (ProxyBridge bridge = new ProxyBridge())
            {
                bridge.Start(new ProxyConfig { Type = "http", Host = "127.0.0.1", Port = upstream.Port, LocalPort = 0 });
                bridge.SetRoute("127.0.0.1", ProxyRoute.Proxy);
                bridge.SetRoute("127.0.0.2", ProxyRoute.Proxy);
                Assert.Equal(2, bridge.ConnectionsSnapshot().RuleCount);

                using (TcpClient first = new TcpClient("127.0.0.1", bridge.Port))
                using (TcpClient second = new TcpClient("127.0.0.1", bridge.Port))
                using (TcpClient third = new TcpClient("127.0.0.1", bridge.Port))
                {
                    WriteAscii(first.GetStream(), "CONNECT 127.0.0.1:443 HTTP/1.1\r\nHost: 127.0.0.1\r\n\r\n");
                    WriteAscii(second.GetStream(), "CONNECT 127.0.0.2:443 HTTP/1.1\r\nHost: 127.0.0.2\r\n\r\n");
                    WriteAscii(third.GetStream(), "CONNECT 127.0.0.3:443 HTTP/1.1\r\nHost: 127.0.0.3\r\n\r\n");
                    Assert.True(ReadAscii(first.GetStream()).Contains("200"));
                    Assert.True(ReadAscii(second.GetStream()).Contains("200"));
                    Assert.True(ReadAscii(third.GetStream()).Contains("200"));
                    WaitForSnapshot(bridge, s => s.Groups.Count == 3);

                    bridge.ResetRoutes();
                    ProxyConnectionsSnapshot remaining = WaitForSnapshot(bridge,
                        s => s.Groups.Count == 1 && s.Groups[0].Host == "127.0.0.3");
                    Assert.Equal(0, remaining.RuleCount);
                }
            }
        }

        [Test]
        public static void Bridge_ManualRouteTakesPrecedenceOverRuBypass()
        {
            using (RawEchoServer target = new RawEchoServer())
            using (RecordingUpstream upstream = new RecordingUpstream())
            using (ProxyBridge bridge = new ProxyBridge())
            {
                bridge.Start(new ProxyConfig
                {
                    Type = "http",
                    Host = "127.0.0.1",
                    Port = upstream.Port,
                    LocalPort = 0,
                    IgnoreRu = true
                });
                bridge.SetGeoList(GeoList.Parse("127.0.0.0/8"));
                bridge.SetRoute("127.0.0.1", ProxyRoute.Proxy);

                using (TcpClient client = new TcpClient("127.0.0.1", bridge.Port))
                {
                    WriteAscii(client.GetStream(),
                        "CONNECT 127.0.0.1:" + target.Port + " HTTP/1.1\r\nHost: 127.0.0.1\r\n\r\n");
                    Assert.True(ReadAscii(client.GetStream()).Contains("200"));
                    WaitForCondition(delegate { return upstream.Connections == 1; });
                    Assert.Equal(0, target.Connections);
                    ProxyConnectionGroup group = WaitForSnapshot(bridge, s => s.Groups.Count == 1).Groups[0];
                    Assert.Equal(ProxyRoute.Proxy, group.Route);
                    Assert.True(group.HasRule);
                }
            }
        }

        [Test]
        public static void Bridge_Snapshot_MarksMixedRoutes()
        {
            using (RawEchoServer target = new RawEchoServer())
            using (RecordingUpstream upstream = new RecordingUpstream())
            using (ProxyBridge bridge = new ProxyBridge())
            {
                bridge.Start(new ProxyConfig
                {
                    Type = "http",
                    Host = "127.0.0.1",
                    Port = upstream.Port,
                    LocalPort = 0,
                    IgnoreRu = true
                });
                bridge.SetGeoList(GeoList.Parse("127.0.0.0/8"));

                using (TcpClient first = new TcpClient("127.0.0.1", bridge.Port))
                {
                    WriteAscii(first.GetStream(), "CONNECT 127.0.0.1:" + target.Port + " HTTP/1.1\r\nHost: 127.0.0.1\r\n\r\n");
                    Assert.True(ReadAscii(first.GetStream()).Contains("200"));

                    bridge.SetGeoList(GeoList.Parse(""));
                    using (TcpClient second = new TcpClient("127.0.0.1", bridge.Port))
                    {
                        WriteAscii(second.GetStream(), "CONNECT 127.0.0.1:" + target.Port + " HTTP/1.1\r\nHost: 127.0.0.1\r\n\r\n");
                        Assert.True(ReadAscii(second.GetStream()).Contains("200"));
                        ProxyConnectionsSnapshot snapshot = WaitForSnapshot(
                            bridge, s => s.Groups.Count == 1 && s.Groups[0].Connections == 2);
                        Assert.True(snapshot.Groups[0].Mixed);
                    }
                }
            }
        }

        [Test]
        public static void ProxyFormModel_DirtyTracksFields()
        {
            ProxyFormModel m = new ProxyFormModel(ProxyConfig.Parse("user:pass@example.com:1080"));
            Assert.True(!m.Dirty);
            m.SetField("host", "other.example.com");
            Assert.True(m.Dirty);
        }

        [Test]
        public static void ProxyFormModel_MasterSwitchInvalid_StaysOff()
        {
            ProxyFormModel m = new ProxyFormModel(new ProxyConfig { LocalPort = 18080 });
            m.SetField("host", "");
            ProxyConfig cfg;
            string error;
            Assert.True(!m.TryBuild(out cfg, out error));
            Assert.True(error.Length > 0);
        }

        [Test]
        public static void ProxyFormModel_ValidConfigBuilds()
        {
            ProxyFormModel m = new ProxyFormModel(new ProxyConfig { LocalPort = 18080 });
            m.SetField("host", "example.com");
            m.SetField("port", "1080");
            ProxyConfig cfg;
            string error;
            Assert.True(m.TryBuild(out cfg, out error));
            Assert.Equal("example.com", cfg.Host);
            Assert.Equal(1080, cfg.Port);
        }

        [Test]
        public static void TzMap_KnownPairs()
        {
            Assert.Equal("Mountain Standard Time", TzMap.WindowsId("America/Denver"));
            Assert.Equal("America/Denver", TzMap.IanaFor("Mountain Standard Time"));
            Assert.Equal("Russian Standard Time", TzMap.WindowsId("Europe/Moscow"));
        }

        [Test]
        public static void TimeZone_ApplyAndRestore()
        {
            FakeTzUtil tz = new FakeTzUtil("Russian Standard Time");
            TimeZoneSettings s = new TimeZoneSettings { Enabled = true };
            TimeZoneController c = new TimeZoneController(s, delegate { }, tz, delegate { return DateTime.UtcNow; });
            c.Apply("America/Denver");
            Assert.Equal("Mountain Standard Time", tz.CurrentId);
            Assert.True(s.Owned);
            c.Restore();
            Assert.Equal("Russian Standard Time", tz.CurrentId);
            Assert.True(!s.Owned);
        }

        [Test]
        public static void TimeZone_DoesNotOverrideUserChange()
        {
            FakeTzUtil tz = new FakeTzUtil("Russian Standard Time");
            TimeZoneSettings s = new TimeZoneSettings { Enabled = true };
            TimeZoneController c = new TimeZoneController(s, delegate { }, tz, delegate { return DateTime.UtcNow; });
            c.Apply("America/Denver");
            tz.CurrentId = "Tokyo Standard Time";
            c.Restore();
            Assert.Equal("Tokyo Standard Time", tz.CurrentId);
        }

        [Test]
        public static void TimeZone_Recover_RestoresOwned()
        {
            FakeTzUtil tz = new FakeTzUtil("Mountain Standard Time");
            TimeZoneSettings s = new TimeZoneSettings
            {
                Enabled = true,
                Owned = true,
                Backup = "Russian Standard Time",
                Applied = "Mountain Standard Time"
            };
            TimeZoneController c = new TimeZoneController(s, delegate { }, tz, delegate { return DateTime.UtcNow; });
            c.Recover();
            Assert.Equal("Russian Standard Time", tz.CurrentId);
            Assert.True(!s.Owned);
        }

        [Test]
        public static void Autostart_TaskXml_LogonWithoutStartBoundary()
        {
            string xml = Autostart.BuildTaskXml("IPTrayNext", @"C:\Apps\IPTrayNext.exe", @"PC\Danil");
            Assert.True(xml.Contains("<LogonTrigger>"));
            Assert.True(!xml.Contains("StartBoundary"));
            Assert.True(xml.Contains("<RunLevel>HighestAvailable</RunLevel>"));
            Assert.True(xml.Contains("<DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>"));
            Assert.True(xml.Contains("<ExecutionTimeLimit>PT0S</ExecutionTimeLimit>"));
            Assert.True(xml.Contains(@"C:\Apps\IPTrayNext.exe"));
            Assert.True(xml.Contains("--autostart"));
        }

        [Test]
        public static void Autostart_TaskXml_EscapesPath()
        {
            string xml = Autostart.BuildTaskXml("IPTrayNext", @"C:\A&B\IPTrayNext.exe", "user");
            Assert.True(xml.Contains("A&amp;B"));
            Assert.True(!xml.Contains("A&B"));
        }

        [Test]
        public static void Autostart_Enable_UsesXmlArgs()
        {
            FakeRunner runner = new FakeRunner(0, "");
            Autostart a = new Autostart(runner, "IPTrayNext", @"C:\Apps\IPTrayNext.exe");
            Assert.True(a.Enable());
            Assert.True(runner.LastArgs.Contains("/Create"));
            Assert.True(runner.LastArgs.Contains("/TN \"IPTrayNext\""));
            Assert.True(runner.LastArgs.Contains("/XML"));
            Assert.True(runner.LastArgs.Contains("/F"));
        }

        [Test]
        public static void Autostart_RefreshPath_SkipsNonInstalledBuild()
        {
            string repo = @"C:\Users\Danil\Documents\OpenCode\IPTray\IPTrayNext-admin.exe";
            Assert.True(Autostart.IsInstalledPath(Autostart.InstalledExePath));
            Assert.True(!Autostart.IsInstalledPath(repo));

            FakeRunner skipped = new FakeRunner(0, "");
            new Autostart(skipped, "IPTrayNext", repo).RefreshPath();
            Assert.Equal(0, skipped.Calls);

            FakeRunner installed = new FakeRunner(0, "");
            new Autostart(installed, "IPTrayNext", Autostart.InstalledExePath).RefreshPath();
            Assert.Equal(2, installed.Calls);
        }

        [Test]
        public static void Autostart_EnableFailure()
        {
            FakeRunner runner = new FakeRunner(1, "denied");
            Autostart a = new Autostart(runner, "IPTrayNext", @"C:\Apps\IPTrayNext.exe");
            Assert.True(!a.Enable());
            Assert.True(!a.IsEnabled());
        }

        [Test]
        public static void Coordinator_Startup_RecoversThenStarts()
        {
            List<string> calls = new List<string>();
            AppCoordinator c = Fakes.Make(calls);
            c.Start();
            Assert.Equal("tz-recover", calls[0]);
            Assert.Equal("sysproxy-recover", calls[1]);
        }

        [Test]
        public static void Coordinator_ProxyEnable_StartsBridgeThenSystemProxy()
        {
            List<string> calls = new List<string>();
            AppCoordinator c = Fakes.Make(calls);
            Assert.True(c.StartProxy());
            Assert.True(calls.IndexOf("bridge-start") >= 0);
            Assert.True(calls.IndexOf("sysproxy-apply") > calls.IndexOf("bridge-start"));
        }

        [Test]
        public static void Coordinator_ProxyFailure_RollsBack()
        {
            List<string> calls = new List<string>();
            AppCoordinator c = Fakes.Make(calls, true);
            Assert.True(!c.StartProxy());
            Assert.True(!c.ProxyEnabled);
            Assert.True(!c.ProxyRunning);
        }

        [Test]
        public static void Coordinator_Shutdown_RestoresInOrder()
        {
            List<string> calls = new List<string>();
            AppCoordinator c = Fakes.Make(calls);
            c.StartProxy();
            c.Shutdown();
            Assert.True(calls.Contains("sysproxy-restore"));
            Assert.True(calls.IndexOf("sysproxy-restore") < calls.IndexOf("tz-restore"));
        }

        [Test]
        public static void Coordinator_KillSwitchFailure_StaysOff()
        {
            List<string> calls = new List<string>();
            AppCoordinator c = Fakes.Make(calls, false, true);
            c.ToggleKillSwitch();
            Assert.True(!c.KillSwitchOn);
        }

        [Test]
        public static void NoConnectionMapInSource()
        {
            string root = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, ".."));
            string source = Path.Combine(root, "src");
            Assert.True(Directory.Exists(source));
            string[] files = Directory.GetFiles(source, "*.cs", SearchOption.AllDirectories);
            for (int i = 0; i < files.Length; i++)
            {
                string text = File.ReadAllText(files[i]);
                Assert.True(!text.Contains("Карта подключения"));
                Assert.True(!text.Contains("ConnectionMap"));
                Assert.True(!text.Contains("MapForm"));
            }
        }

        [Test]
        public static void Coordinator_SavesDisabledProxyFields()
        {
            List<string> calls = new List<string>();
            AppCoordinator c = Fakes.Make(calls);
            ProxyConfig config = ProxyConfig.Parse("user:pass@new.example.com:1080");
            Assert.True(c.SaveProxyConfig(config, false));
            Assert.Equal("new.example.com", c.Settings.Proxy.Host);
            Assert.Equal(1080, c.Settings.Proxy.Port);
            Assert.True(!c.Settings.Proxy.Enabled);
        }

        [Test]
        public static void Coordinator_SaveProxyConfig_PreservesRoutes()
        {
            List<string> calls = new List<string>();
            AppCoordinator coordinator = Fakes.Make(calls);
            coordinator.Settings.Proxy.Routes["youtube.com"] = ProxyRoutes.VpnValue;

            ProxyConfig config = ProxyConfig.Parse("user:pass@new.example.com:1080");
            Assert.True(coordinator.SaveProxyConfig(config, false));
            Assert.Equal(ProxyRoutes.VpnValue, coordinator.Settings.Proxy.Routes["youtube.com"]);
            Assert.Equal(ProxyRoutes.VpnValue, config.Routes["youtube.com"]);
        }

        [Test]
        public static void WfpPlan_DnsPermitHasAppIdAndPort()
        {
            IReadOnlyList<WfpFilterSpec> plan = WfpFilterPlan.Build(100, 1, new[] { @"C:\Happ\happd.exe" });
            bool found = false;
            for (int i = 0; i < plan.Count; i++)
            {
                WfpFilterSpec spec = plan[i];
                if (spec.Port == 53 && !string.IsNullOrEmpty(spec.AppId) && spec.AppId.EndsWith("svchost.exe", StringComparison.OrdinalIgnoreCase))
                    found = true;
            }
            Assert.True(found);
        }

        [Test]
        public static void SystemProxy_PartialFailure_RestoresSnapshot()
        {
            FakeRegistryStore store = new FakeRegistryStore();
            store.FailOnWriteNumber = 3;
            SystemProxy sp = new SystemProxy(store);
            Assert.True(!sp.Apply(18080));
            Assert.Equal(0, store.Read("ProxyEnable"));
        }

        [Test]
        public static void TimeZone_ManualChange_NotOverwritten()
        {
            FakeTzUtil tz = new FakeTzUtil("Russian Standard Time");
            TimeZoneSettings s = new TimeZoneSettings { Enabled = true };
            TimeZoneController c = new TimeZoneController(s, delegate { }, tz, delegate { return DateTime.UtcNow; });
            c.Apply("America/Denver");
            tz.CurrentId = "Tokyo Standard Time";
            c.Apply("Europe/London");
            Assert.Equal("Tokyo Standard Time", tz.CurrentId);
        }

        [Test]
        public static void GeoList_Download_UsesUrlsAndParses()
        {
            FakeGeoDownloader downloader = new FakeGeoDownloader("5.8.0.0/16\n");
            GeoList geo = GeoList.Download(downloader, 1000);
            Assert.True(geo.Contains(IPAddress.Parse("5.8.1.1")));
            Assert.True(downloader.Calls > 0);
        }

        [Test]
        public static void Coordinator_NoTunnel_ReportsBlocked()
        {
            List<string> calls = new List<string>();
            AppCoordinator c = Fakes.Make(calls, false, false, false);
            c.ToggleKillSwitch();
            c.OnNetworkChanged();
            Assert.True(c.ProxyBlocked);
        }

        [Test]
        public static void Switch_Toggle_RaisesOnce()
        {
            using (Switch s = new Switch())
            {
                int count = 0;
                s.Toggled += delegate { count++; };
                s.Toggle();
                Assert.True(s.IsOn);
                Assert.Equal(1, count);
            }
        }

        [Test]
        public static void TextField_Password_UsesPasswordChar()
        {
            using (TextField f = new TextField { Password = true })
            {
                f.Value = "secret";
                Assert.Equal('\u25CF', f.PasswordCharForTest);
            }
        }

        [Test]
        public static void TextField_PlaceholderKeepsRoundedBorderVisible()
        {
            using (Form host = new Form())
            using (TextField field = new TextField { LabelText = "ПОИСК", Placeholder = "x" })
            {
                host.FormBorderStyle = FormBorderStyle.None;
                host.BackColor = Tokens.Bg;
                host.ClientSize = new Size(480, 120);
                field.SetBounds(16, 20, 448, 72);
                host.Controls.Add(field);
                host.Show();
                Application.DoEvents();

                float k = field.DeviceDpi / 96f;
                using (Bitmap bmp = new Bitmap(host.Width, host.Height))
                {
                    host.DrawToBitmap(bmp, new Rectangle(0, 0, bmp.Width, bmp.Height));
                    int sampleX = field.Left + field.Width / 2;
                    int top = field.Top + (int)Math.Floor(21f * k);
                    int bottom = field.Top + (int)Math.Ceiling(24f * k);
                    int maxRed = 0;
                    for (int y = top; y <= bottom && y < bmp.Height; y++)
                        maxRed = Math.Max(maxRed, bmp.GetPixel(sampleX, y).R);
                    Assert.True(maxRed >= 0x50,
                        "Placeholder label covered the field's top border (max red " + maxRed + ")");
                }
                host.Close();
            }
        }

        [Test]
        public static void ConnectionText_CountPlural()
        {
            Assert.Equal("1 соединение", ConnectionText.Count(1));
            Assert.Equal("2 соединения", ConnectionText.Count(2));
            Assert.Equal("5 соединений", ConnectionText.Count(5));
            Assert.Equal("11 соединений", ConnectionText.Count(11));
            Assert.Equal("21 соединение", ConnectionText.Count(21));
            Assert.Equal("-2147483648 соединений", ConnectionText.Count(int.MinValue));
        }

        [Test]
        public static void ConnectionText_MatchesSearch()
        {
            Assert.True(ConnectionText.Matches("youtube.com", "YouTube"));
            Assert.True(ConnectionText.Matches("youtube.com", "  you  "));
            Assert.True(ConnectionText.Matches("github.com", ""));
            Assert.True(!ConnectionText.Matches("github.com", "YouTube"));
        }

        [Test]
        public static void ConnectionsForm_ActiveGroupsRemainVisibleWithErrors()
        {
            bool providerThrows = false;
            ProxyConnectionGroup group = new ProxyConnectionGroup
            {
                Host = "healthy.example",
                Connections = 2,
                Route = ProxyRoute.Proxy
            };
            ProxyConnectionsSnapshot initial = new ProxyConnectionsSnapshot
            {
                Running = true,
                Groups = new List<ProxyConnectionGroup> { group }
            };

            using (ConnectionsForm form = new ConnectionsForm(delegate
            {
                if (providerThrows)
                    throw new InvalidOperationException("snapshot source unavailable");
                return initial;
            }, null, null, null))
            {
                form.Show();
                Application.DoEvents();

                ProxyConnectionsSnapshot errorSnapshot = new ProxyConnectionsSnapshot
                {
                    Running = true,
                    Error = "one request failed",
                    Groups = new List<ProxyConnectionGroup> { group }
                };
                typeof(ConnectionsForm)
                    .GetMethod("ApplySnapshot", global::System.Reflection.BindingFlags.NonPublic | global::System.Reflection.BindingFlags.Instance)
                    .Invoke(form, new object[] { errorSnapshot });
                Application.DoEvents();

                Control list = (Control)typeof(ConnectionsForm)
                    .GetField("_list", global::System.Reflection.BindingFlags.NonPublic | global::System.Reflection.BindingFlags.Instance)
                    .GetValue(form);
                Label hint = (Label)typeof(ConnectionsForm)
                    .GetField("_hint", global::System.Reflection.BindingFlags.NonPublic | global::System.Reflection.BindingFlags.Instance)
                    .GetValue(form);
                Assert.True(list.Visible);
                Assert.Equal(1, list.Controls.Count);
                Assert.True(hint.Text.Contains("one request failed"));

                providerThrows = true;
                typeof(ConnectionsForm)
                    .GetMethod("RefreshSnapshot", global::System.Reflection.BindingFlags.NonPublic | global::System.Reflection.BindingFlags.Instance)
                    .Invoke(form, null);
                Application.DoEvents();

                Assert.True(list.Visible);
                Assert.Equal(1, list.Controls.Count);
                Assert.True(hint.Text.Contains("snapshot source unavailable"));
                form.Close();
            }
        }

        [Test]
        public static void ConnectionsForm_ListClipsRowsToRoundedCard()
        {
            ProxyConnectionsSnapshot snapshot = new ProxyConnectionsSnapshot
            {
                Running = true,
                Groups = new List<ProxyConnectionGroup>
                {
                    new ProxyConnectionGroup
                    {
                        Host = "rounded.example",
                        Connections = 1,
                        Route = ProxyRoute.Proxy
                    }
                }
            };
            using (ConnectionsForm form = new ConnectionsForm(delegate { return snapshot; }, null, null, null))
            {
                form.Show();
                Application.DoEvents();
                Control list = (Control)typeof(ConnectionsForm)
                    .GetField("_list", global::System.Reflection.BindingFlags.NonPublic | global::System.Reflection.BindingFlags.Instance)
                    .GetValue(form);
                Assert.True(list.Region != null);
                Assert.Equal(1, list.Controls.Count);
                using (Graphics graphics = list.CreateGraphics())
                {
                    Assert.True(!list.Region.IsVisible(new Point(0, 0), graphics));
                    Assert.True(list.Region.IsVisible(new Point(list.Width / 2, 1), graphics));
                }
                form.Close();
            }
        }

        [Test]
        public static void ConnectionsForm_ShowsVpnRuleRow()
        {
            ProxyConnectionsSnapshot snapshot = new ProxyConnectionsSnapshot
            {
                Running = true,
                RuleCount = 1,
                Groups = new List<ProxyConnectionGroup>
                {
                    new ProxyConnectionGroup
                    {
                        Host = "vpn.example",
                        Connections = 2,
                        Route = ProxyRoute.Vpn,
                        HasRule = true
                    }
                }
            };
            using (ConnectionsForm form = new ConnectionsForm(delegate { return snapshot; }, null, null, null))
            {
                form.Show();
                Application.DoEvents();
                Dictionary<string, ConnectionRow> rows = (Dictionary<string, ConnectionRow>)typeof(ConnectionsForm)
                    .GetField("_rows", global::System.Reflection.BindingFlags.NonPublic | global::System.Reflection.BindingFlags.Instance)
                    .GetValue(form);
                ConnectionRow row = rows["vpn.example"];
                SegmentedControl route = (SegmentedControl)typeof(ConnectionRow)
                    .GetField("_route", global::System.Reflection.BindingFlags.NonPublic | global::System.Reflection.BindingFlags.Instance)
                    .GetValue(row);
                IconButton reset = (IconButton)typeof(ConnectionRow)
                    .GetField("_reset", global::System.Reflection.BindingFlags.NonPublic | global::System.Reflection.BindingFlags.Instance)
                    .GetValue(row);
                Assert.Equal(1, route.SelectedIndex);
                Assert.True(route.Visible);
                Assert.True(reset.Visible);
                form.Close();
            }
        }

        [Test]
        public static void ConnectionsForm_ShowsInactiveVpnRuleRow()
        {
            ProxyConnectionsSnapshot snapshot = new ProxyConnectionsSnapshot
            {
                Running = true,
                RuleCount = 1,
                Groups = new List<ProxyConnectionGroup>(),
                Rules = new Dictionary<string, ProxyRoute>()
            };
            snapshot.Rules["vpn.example"] = ProxyRoute.Vpn;

            using (ConnectionsForm form = new ConnectionsForm(delegate { return snapshot; }, null, null, null))
            {
                form.Show();
                Application.DoEvents();
                Dictionary<string, ConnectionRow> rows = (Dictionary<string, ConnectionRow>)typeof(ConnectionsForm)
                    .GetField("_rows", global::System.Reflection.BindingFlags.NonPublic | global::System.Reflection.BindingFlags.Instance)
                    .GetValue(form);
                Assert.True(rows.ContainsKey("vpn.example"));
                ConnectionRow row = rows["vpn.example"];
                SegmentedControl route = (SegmentedControl)typeof(ConnectionRow)
                    .GetField("_route", global::System.Reflection.BindingFlags.NonPublic | global::System.Reflection.BindingFlags.Instance)
                    .GetValue(row);
                IconButton reset = (IconButton)typeof(ConnectionRow)
                    .GetField("_reset", global::System.Reflection.BindingFlags.NonPublic | global::System.Reflection.BindingFlags.Instance)
                    .GetValue(row);
                ProxyConnectionGroup group = (ProxyConnectionGroup)typeof(ConnectionRow)
                    .GetField("_group", global::System.Reflection.BindingFlags.NonPublic | global::System.Reflection.BindingFlags.Instance)
                    .GetValue(row);
                Assert.Equal(1, route.SelectedIndex);
                Assert.True(reset.Visible);
                Assert.True(group.Inactive);
                Assert.Equal(0, group.Connections);
                form.Close();
            }
        }

        [Test]
        public static void ConnectionsForm_SnapshotUpdate_KeepsScrollPosition()
        {
            List<ProxyConnectionGroup> groups = new List<ProxyConnectionGroup>();
            for (int i = 0; i < 20; i++)
                groups.Add(new ProxyConnectionGroup
                {
                    Host = "host" + i.ToString("00") + ".example",
                    Connections = 1,
                    Route = ProxyRoute.Proxy
                });
            ProxyConnectionsSnapshot snapshot = new ProxyConnectionsSnapshot
            {
                Running = true,
                Groups = groups
            };
            using (ConnectionsForm form = new ConnectionsForm(delegate { return snapshot; }, null, null, null))
            {
                form.Show();
                Application.DoEvents();
                global::System.Windows.Forms.Timer timer = (global::System.Windows.Forms.Timer)typeof(ConnectionsForm)
                    .GetField("_timer", global::System.Reflection.BindingFlags.NonPublic | global::System.Reflection.BindingFlags.Instance)
                    .GetValue(form);
                timer.Stop();
                ScrollableControl list = (ScrollableControl)typeof(ConnectionsForm)
                    .GetField("_list", global::System.Reflection.BindingFlags.NonPublic | global::System.Reflection.BindingFlags.Instance)
                    .GetValue(form);
                list.AutoScrollPosition = new Point(0, 300);
                Application.DoEvents();
                int before = list.VerticalScroll.Value;
                Assert.True(before > 0, "list must be scrollable");
                typeof(ConnectionsForm)
                    .GetMethod("ApplySnapshot", global::System.Reflection.BindingFlags.NonPublic | global::System.Reflection.BindingFlags.Instance)
                    .Invoke(form, new object[] { snapshot });
                Application.DoEvents();
                Assert.Equal(before, list.VerticalScroll.Value);
                form.Close();
            }
        }

        [Test]
        public static void ConnectionsForm_SnapshotUpdate_KeepsVisibleHostWhenAboveRowRemoved()
        {
            List<ProxyConnectionGroup> groups = new List<ProxyConnectionGroup>();
            for (int i = 0; i < 20; i++)
                groups.Add(new ProxyConnectionGroup
                {
                    Host = "host" + i.ToString("00") + ".example",
                    Connections = 1,
                    Route = ProxyRoute.Proxy
                });
            ProxyConnectionsSnapshot initial = new ProxyConnectionsSnapshot
            {
                Running = true,
                Groups = groups
            };
            List<ProxyConnectionGroup> withoutFirst = new List<ProxyConnectionGroup>(groups);
            withoutFirst.RemoveAt(0);
            ProxyConnectionsSnapshot updated = new ProxyConnectionsSnapshot
            {
                Running = true,
                Groups = withoutFirst
            };

            using (ConnectionsForm form = new ConnectionsForm(delegate { return initial; }, null, null, null))
            {
                form.Show();
                Application.DoEvents();
                ((global::System.Windows.Forms.Timer)typeof(ConnectionsForm)
                    .GetField("_timer", global::System.Reflection.BindingFlags.NonPublic | global::System.Reflection.BindingFlags.Instance)
                    .GetValue(form)).Stop();
                ScrollableControl list = (ScrollableControl)typeof(ConnectionsForm)
                    .GetField("_list", global::System.Reflection.BindingFlags.NonPublic | global::System.Reflection.BindingFlags.Instance)
                    .GetValue(form);
                Dictionary<string, ConnectionRow> rows = (Dictionary<string, ConnectionRow>)typeof(ConnectionsForm)
                    .GetField("_rows", global::System.Reflection.BindingFlags.NonPublic | global::System.Reflection.BindingFlags.Instance)
                    .GetValue(form);
                list.AutoScrollPosition = new Point(0, 300);
                Application.DoEvents();
                int beforeOffset = rows["host05.example"].Top;
                typeof(ConnectionsForm)
                    .GetMethod("ApplySnapshot", global::System.Reflection.BindingFlags.NonPublic | global::System.Reflection.BindingFlags.Instance)
                    .Invoke(form, new object[] { updated });
                Application.DoEvents();
                int afterOffset = rows["host05.example"].Top;
                Assert.Equal(beforeOffset, afterOffset);
                form.Close();
            }
        }

        [Test]
        public static void ConnectionsForm_ScrollActivity_DefersSnapshotUpdate()
        {
            ProxyConnectionGroup group = new ProxyConnectionGroup
            {
                Host = "scroll.example",
                Connections = 1,
                Route = ProxyRoute.Proxy
            };
            ProxyConnectionsSnapshot current = new ProxyConnectionsSnapshot
            {
                Running = true,
                Groups = new List<ProxyConnectionGroup> { group }
            };
            using (ConnectionsForm form = new ConnectionsForm(delegate { return current; }, null, null, null))
            {
                form.Show();
                Application.DoEvents();
                ((global::System.Windows.Forms.Timer)typeof(ConnectionsForm)
                    .GetField("_timer", global::System.Reflection.BindingFlags.NonPublic | global::System.Reflection.BindingFlags.Instance)
                    .GetValue(form)).Stop();
                Dictionary<string, ConnectionRow> rows = (Dictionary<string, ConnectionRow>)typeof(ConnectionsForm)
                    .GetField("_rows", global::System.Reflection.BindingFlags.NonPublic | global::System.Reflection.BindingFlags.Instance)
                    .GetValue(form);
                ProxyConnectionGroup changed = new ProxyConnectionGroup
                {
                    Host = "scroll.example",
                    Connections = 5,
                    Route = ProxyRoute.Proxy
                };
                current = new ProxyConnectionsSnapshot
                {
                    Running = true,
                    Groups = new List<ProxyConnectionGroup> { changed }
                };

                object list = typeof(ConnectionsForm)
                    .GetField("_list", global::System.Reflection.BindingFlags.NonPublic | global::System.Reflection.BindingFlags.Instance)
                    .GetValue(form);
                typeof(Card)
                    .GetMethod("OnScrollActivity", global::System.Reflection.BindingFlags.NonPublic | global::System.Reflection.BindingFlags.Instance)
                    .Invoke(list, new object[] { EventArgs.Empty });
                typeof(ConnectionsForm)
                    .GetMethod("RefreshSnapshot", global::System.Reflection.BindingFlags.NonPublic | global::System.Reflection.BindingFlags.Instance)
                    .Invoke(form, null);
                Application.DoEvents();
                Assert.Equal(1, ((ProxyConnectionGroup)typeof(ConnectionRow)
                    .GetField("_group", global::System.Reflection.BindingFlags.NonPublic | global::System.Reflection.BindingFlags.Instance)
                    .GetValue(rows["scroll.example"])).Connections);

                DateTime deadline = DateTime.UtcNow.AddMilliseconds(600);
                while (DateTime.UtcNow < deadline &&
                       ((ProxyConnectionGroup)typeof(ConnectionRow)
                           .GetField("_group", global::System.Reflection.BindingFlags.NonPublic | global::System.Reflection.BindingFlags.Instance)
                           .GetValue(rows["scroll.example"])).Connections != 5)
                {
                    Application.DoEvents();
                    Thread.Sleep(10);
                }
                Assert.Equal(5, ((ProxyConnectionGroup)typeof(ConnectionRow)
                    .GetField("_group", global::System.Reflection.BindingFlags.NonPublic | global::System.Reflection.BindingFlags.Instance)
                    .GetValue(rows["scroll.example"])).Connections);
                form.Close();
            }
        }

        [Test]
        public static void ConnectionRow_HoverRemainsActiveOverChildControls()
        {
            Point originalCursor = Cursor.Position;
            try
            {
                using (Form form = new Form())
                using (ConnectionRow row = new ConnectionRow(
                    new ProxyConnectionGroup { Host = "hover.example", Connections = 1, Route = ProxyRoute.Proxy },
                    null,
                    null))
                {
                    form.StartPosition = FormStartPosition.Manual;
                    form.Location = new Point(40, 40);
                    form.ClientSize = new Size(500, 100);
                    form.ShowInTaskbar = false;
                    row.SetBounds(0, 0, 400, 60);
                    form.Controls.Add(row);
                    form.Show();
                    Application.DoEvents();

                    Control route = (Control)typeof(ConnectionRow)
                        .GetField("_route", global::System.Reflection.BindingFlags.NonPublic | global::System.Reflection.BindingFlags.Instance)
                        .GetValue(row);
                    AnimatedFloat hover = (AnimatedFloat)typeof(ConnectionRow)
                        .GetField("_hover", global::System.Reflection.BindingFlags.NonPublic | global::System.Reflection.BindingFlags.Instance)
                        .GetValue(row);
                    int childEntered = 0;
                    route.MouseEnter += delegate { childEntered++; };
                    Cursor.Position = route.PointToScreen(new Point(route.Width / 2, route.Height / 2));
                    Application.DoEvents();
                    typeof(ConnectionRow)
                        .GetMethod("OnMouseEnter", global::System.Reflection.BindingFlags.NonPublic | global::System.Reflection.BindingFlags.Instance)
                        .Invoke(row, new object[] { EventArgs.Empty });
                    typeof(Control)
                        .GetMethod("OnMouseEnter", global::System.Reflection.BindingFlags.NonPublic | global::System.Reflection.BindingFlags.Instance)
                        .Invoke(route, new object[] { EventArgs.Empty });
                    typeof(ConnectionRow)
                        .GetMethod("OnMouseLeave", global::System.Reflection.BindingFlags.NonPublic | global::System.Reflection.BindingFlags.Instance)
                        .Invoke(row, new object[] { EventArgs.Empty });

                    DateTime deadline = DateTime.UtcNow.AddMilliseconds(500);
                    while (DateTime.UtcNow < deadline && hover.Value < 0.9f)
                    {
                        Application.DoEvents();
                        Thread.Sleep(10);
                    }
                    Assert.True(hover.Value >= 0.9f,
                        "hover=" + hover.Value + ", childEntered=" + childEntered +
                        ", cursor=" + Cursor.Position + ", route=" + route.RectangleToScreen(route.ClientRectangle));
                    form.Close();
                }
            }
            finally
            {
                Cursor.Position = originalCursor;
            }
        }

        private sealed class TestSegment : SegmentedControl
        {
            public void Press(Keys key)
            {
                OnKeyDown(new KeyEventArgs(key));
            }
        }

        [Test]
        public static void SegmentedControl_KeyboardMovesSelection()
        {
            using (TestSegment control = new TestSegment())
            {
                control.Options = new string[] { "Прокси", "ВПН" };
                control.Press(Keys.Right);
                Assert.Equal(1, control.SelectedIndex);
                control.Press(Keys.Left);
                Assert.Equal(0, control.SelectedIndex);
            }
        }

        [Test]
        public static void Motion_EaseSwitch_Monotonic()
        {
            double last = 0;
            for (int i = 0; i <= 20; i++)
            {
                double v = Motion.EaseSwitch(i / 20.0);
                Assert.True(v >= last - 0.0001);
                last = v;
            }
        }

        [Test]
        public static void Theme_Scale_UsesDpi()
        {
            Assert.Equal(15, Theme.S(10, 1.5f));
            Assert.Equal(10, Theme.S(10, 1.0f));
        }

        [Test]
        public static void Theme_Px_UsesCssPixels()
        {
            using (Font body = Theme.Px(15f, FontWeight.Regular))
            using (Font title = Theme.Px(20f, FontWeight.Semibold))
            {
                Assert.True(Math.Abs(body.SizeInPoints - 11.25f) < 0.05f);
                Assert.True(Math.Abs(title.SizeInPoints - 15f) < 0.05f);
            }
        }

        [Test]
        public static void Tokens_MatchApricot()
        {
            Assert.Equal(Color.FromArgb(0x0f, 0x0f, 0x10), Tokens.Bg);
            Assert.Equal(Color.FromArgb(0xff, 0x7a, 0x1a), Tokens.Accent);
        }

        [Test]
        public static void Motion_EaseOut_Endpoints()
        {
            Assert.Equal(0.0, Motion.EaseOut(0));
            Assert.Equal(1.0, Motion.EaseOut(1));
            Assert.True(Motion.EaseOut(0.5) > 0.5);
        }

        [Test]
        public static void TrayWarningIcon_DrawsFullRedField()
        {
            using (Bitmap bitmap = new Bitmap(32, 32))
            {
                using (Graphics g = Graphics.FromImage(bitmap))
                {
                    g.Clear(Color.Transparent);
                    TrayWarningIcon.Draw(g, 32);
                }
                Assert.True(CountRed(bitmap) > 500, "full red field");
                Assert.True(CountWhite(bitmap) > 5, "white exclamation");
            }
        }

        [Test]
        public static void Theme_WarningIcon_IsFullRed()
        {
            using (Bitmap icon = Theme.WarningIcon().ToBitmap())
            {
                Assert.True(CountRed(icon) > 500, "warning icon red field");
                Assert.True(CountWhite(icon) > 5, "warning icon exclamation");
            }
        }

        private static int CountRed(Bitmap bitmap)
        {
            int count = 0;
            for (int x = 0; x < bitmap.Width; x++)
                for (int y = 0; y < bitmap.Height; y++)
                {
                    Color c = bitmap.GetPixel(x, y);
                    if (c.R >= 200 && c.G >= 60 && c.G <= 140 && c.B >= 60 && c.B <= 140)
                        count++;
                }
            return count;
        }

        private static int CountWhite(Bitmap bitmap)
        {
            int count = 0;
            for (int x = 0; x < bitmap.Width; x++)
                for (int y = 0; y < bitmap.Height; y++)
                {
                    Color c = bitmap.GetPixel(x, y);
                    if (c.R >= 225 && c.G >= 225 && c.B >= 225)
                        count++;
                }
            return count;
        }

        private static void WriteAscii(NetworkStream stream, string text)
        {
            TestIo.WriteAscii(stream, text);
        }

        private static string ReadAscii(NetworkStream stream)
        {
            return TestIo.ReadAscii(stream);
        }

        private static ProxyConnectionsSnapshot WaitForSnapshot(
            ProxyBridge bridge,
            Func<ProxyConnectionsSnapshot, bool> predicate,
            int timeoutMs = 3000)
        {
            DateTime deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
            while (DateTime.UtcNow < deadline)
            {
                ProxyConnectionsSnapshot snapshot = bridge.ConnectionsSnapshot();
                if (predicate(snapshot))
                    return snapshot;
                Thread.Sleep(25);
            }
            throw new TimeoutException("Snapshot condition was not met");
        }

        private static void WaitForCondition(Func<bool> predicate, int timeoutMs = 3000)
        {
            DateTime deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
            while (DateTime.UtcNow < deadline)
            {
                if (predicate())
                    return;
                Thread.Sleep(10);
            }
            if (!predicate())
                throw new TimeoutException("Condition was not met");
        }
    }

    internal sealed class EchoUpstream : IDisposable
    {
        private readonly TcpListener _listener;
        private readonly Thread _thread;

        public int Port { get; private set; }

        public EchoUpstream()
        {
            _listener = new TcpListener(IPAddress.Loopback, 0);
            _listener.Start();
            Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
            _thread = new Thread(Run);
            _thread.IsBackground = true;
            _thread.Start();
        }

        private void Run()
        {
            try
            {
                using (TcpClient client = _listener.AcceptTcpClient())
                using (NetworkStream stream = client.GetStream())
                {
                    stream.ReadTimeout = 2000;
                    byte[] buffer = new byte[4096];
                    int read = stream.Read(buffer, 0, buffer.Length);
                    TestIo.WriteAscii(stream, "HTTP/1.1 200 Connection Established\r\n\r\n");
                    while (true)
                    {
                        read = stream.Read(buffer, 0, buffer.Length);
                        if (read <= 0)
                            break;
                        stream.Write(buffer, 0, read);
                    }
                }
            }
            catch
            {
            }
        }

        public void Dispose()
        {
            try { _listener.Stop(); }
            catch { }
        }
    }

    internal sealed class MultiEchoUpstream : IDisposable
    {
        private readonly TcpListener _listener;
        private readonly Thread _thread;

        public int Port { get; private set; }

        public MultiEchoUpstream()
        {
            _listener = new TcpListener(IPAddress.Loopback, 0);
            _listener.Start();
            Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
            _thread = new Thread(Run);
            _thread.IsBackground = true;
            _thread.Start();
        }

        private void Run()
        {
            while (true)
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
                Thread thread = new Thread(new ThreadStart(delegate { Serve(client); }));
                thread.IsBackground = true;
                thread.Start();
            }
        }

        private static void Serve(TcpClient client)
        {
            try
            {
                using (client)
                using (NetworkStream stream = client.GetStream())
                {
                    stream.ReadTimeout = 2000;
                    byte[] buffer = new byte[4096];
                    int read = stream.Read(buffer, 0, buffer.Length);
                    if (read <= 0)
                        return;
                    TestIo.WriteAscii(stream, "HTTP/1.1 200 Connection Established\r\n\r\n");
                    while (true)
                    {
                        read = stream.Read(buffer, 0, buffer.Length);
                        if (read <= 0)
                            break;
                        stream.Write(buffer, 0, read);
                    }
                }
            }
            catch
            {
            }
        }

        public void Dispose()
        {
            try { _listener.Stop(); }
            catch { }
        }
    }

    internal sealed class RecordingUpstream : IDisposable
    {
        private readonly TcpListener _listener;
        private readonly Thread _thread;
        private int _connections;

        public int Port { get; private set; }
        public int Connections { get { return Interlocked.CompareExchange(ref _connections, 0, 0); } }

        public RecordingUpstream()
        {
            _listener = new TcpListener(IPAddress.Loopback, 0);
            _listener.Start();
            Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
            _thread = new Thread(Run);
            _thread.IsBackground = true;
            _thread.Start();
        }

        private void Run()
        {
            while (true)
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
                Interlocked.Increment(ref _connections);
                Thread thread = new Thread(new ThreadStart(delegate { Serve(client); }));
                thread.IsBackground = true;
                thread.Start();
            }
        }

        private static void Serve(TcpClient client)
        {
            try
            {
                using (client)
                using (NetworkStream stream = client.GetStream())
                {
                    stream.ReadTimeout = 2000;
                    byte[] buffer = new byte[4096];
                    int read = stream.Read(buffer, 0, buffer.Length);
                    if (read <= 0)
                        return;
                    TestIo.WriteAscii(stream, "HTTP/1.1 200 Connection Established\r\n\r\n");
                    while (true)
                    {
                        read = stream.Read(buffer, 0, buffer.Length);
                        if (read <= 0)
                            break;
                        stream.Write(buffer, 0, read);
                    }
                }
            }
            catch
            {
            }
        }

        public void Dispose()
        {
            try { _listener.Stop(); }
            catch { }
        }
    }

    internal sealed class SilentHttpUpstream : IDisposable
    {
        private readonly TcpListener _listener;
        private readonly Thread _thread;
        private readonly ManualResetEvent _accepted = new ManualResetEvent(false);
        private int _connections;

        public int Port { get; private set; }
        public int Connections { get { return Interlocked.CompareExchange(ref _connections, 0, 0); } }

        public SilentHttpUpstream()
        {
            _listener = new TcpListener(IPAddress.Loopback, 0);
            _listener.Start();
            Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
            _thread = new Thread(Run);
            _thread.IsBackground = true;
            _thread.Start();
        }

        public bool WaitForConnection(int timeoutMs)
        {
            return _accepted.WaitOne(timeoutMs);
        }

        private void Run()
        {
            while (true)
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
                Interlocked.Increment(ref _connections);
                _accepted.Set();
                Thread thread = new Thread(new ThreadStart(delegate { Serve(client); }));
                thread.IsBackground = true;
                thread.Start();
            }
        }

        private static void Serve(TcpClient client)
        {
            try
            {
                using (client)
                using (NetworkStream stream = client.GetStream())
                {
                    stream.ReadTimeout = 30000;
                    byte[] buffer = new byte[4096];
                    while (stream.Read(buffer, 0, buffer.Length) > 0)
                    {
                    }
                }
            }
            catch
            {
            }
        }

        public void Dispose()
        {
            try { _listener.Stop(); }
            catch { }
            try { _thread.Join(1000); }
            catch { }
            _accepted.Dispose();
        }
    }

    internal sealed class RawEchoServer : IDisposable
    {
        private readonly TcpListener _listener;
        private readonly Thread _thread;
        private int _connections;

        public int Port { get; private set; }
        public int Connections { get { return Interlocked.CompareExchange(ref _connections, 0, 0); } }

        public RawEchoServer()
        {
            _listener = new TcpListener(IPAddress.Loopback, 0);
            _listener.Start();
            Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
            _thread = new Thread(Run);
            _thread.IsBackground = true;
            _thread.Start();
        }

        private void Run()
        {
            while (true)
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
                Interlocked.Increment(ref _connections);
                Thread thread = new Thread(new ThreadStart(delegate { Serve(client); }));
                thread.IsBackground = true;
                thread.Start();
            }
        }

        private static void Serve(TcpClient client)
        {
            try
            {
                using (client)
                using (NetworkStream stream = client.GetStream())
                {
                    stream.ReadTimeout = 2000;
                    byte[] buffer = new byte[4096];
                    while (true)
                    {
                        int read = stream.Read(buffer, 0, buffer.Length);
                        if (read <= 0)
                            break;
                        stream.Write(buffer, 0, read);
                    }
                }
            }
            catch
            {
            }
        }

        public void Dispose()
        {
            try { _listener.Stop(); }
            catch { }
        }
    }

    internal static class TestIo
    {
        public static void WriteAscii(NetworkStream stream, string text)
        {
            byte[] data = Encoding.ASCII.GetBytes(text);
            stream.Write(data, 0, data.Length);
            stream.Flush();
        }

        public static string ReadAscii(NetworkStream stream)
        {
            stream.ReadTimeout = 2000;
            byte[] buffer = new byte[4096];
            int read = stream.Read(buffer, 0, buffer.Length);
            return Encoding.ASCII.GetString(buffer, 0, read);
        }
    }

    internal static class Fakes
    {
        public static AppCoordinator Make(List<string> calls, bool failProxy = false, bool failKill = false, bool hasTunnel = true)
        {
            AppSettings settings = new AppSettings();
            settings.Proxy.Host = "example.com";
            settings.Proxy.Port = 1080;
            settings.Proxy.LocalPort = 18080;
            return new AppCoordinator(
                settings,
                delegate { },
                new FakeKillSwitchService(calls, failKill),
                new FakeProxyService(calls, failProxy),
                new FakeSystemProxyService(calls),
                new FakeTimeZoneService(calls),
                new FakeAutostartService(calls),
                delegate { return hasTunnel; });
        }
    }

    internal sealed class FakeGeoDownloader : IGeoDownloader
    {
        private readonly string _text;

        public int Calls { get; private set; }

        public FakeGeoDownloader(string text)
        {
            _text = text;
        }

        public string Get(string url, int timeoutMs)
        {
            Calls++;
            return _text;
        }
    }

    internal sealed class FakeKillSwitchService : IKillSwitchService
    {
        private readonly List<string> _calls;
        private readonly bool _fail;
        private bool _on;

        public FakeKillSwitchService(List<string> calls, bool fail)
        {
            _calls = calls;
            _fail = fail;
        }

        public bool IsOn { get { return _on; } }
        public bool Available { get { return true; } }
        public string LastError { get { return _fail ? "failed" : null; } }

        public bool Enable()
        {
            _calls.Add("ks-enable");
            _on = !_fail;
            return _on;
        }

        public void Disable()
        {
            _calls.Add("ks-disable");
            _on = false;
        }

        public void Refresh() { }
    }

    internal sealed class FakeProxyService : IProxyService
    {
        private readonly List<string> _calls;
        private readonly bool _fail;
        private bool _running;

        public FakeProxyService(List<string> calls, bool fail)
        {
            _calls = calls;
            _fail = fail;
        }

        public bool Running { get { return _running; } }

        public bool Start(ProxyConfig config)
        {
            _calls.Add("bridge-start");
            if (_fail)
                return false;
            _running = true;
            return true;
        }

        public void Stop()
        {
            _calls.Add("bridge-stop");
            _running = false;
        }

        public ProxyStatus Status()
        {
            ProxyStatus status = new ProxyStatus();
            status.Configured = true;
            status.Enabled = true;
            status.Running = _running;
            status.LocalPort = 18080;
            return status;
        }
    }

    internal sealed class FakeSystemProxyService : ISystemProxyService
    {
        private readonly List<string> _calls;
        private SystemProxyBackup _backup = new SystemProxyBackup();
        private bool _owned;

        public FakeSystemProxyService(List<string> calls)
        {
            _calls = calls;
        }

        public SystemProxyBackup Backup { get { return _backup; } }
        public bool Owned { get { return _owned; } }

        public bool Apply(int port)
        {
            _calls.Add("sysproxy-apply");
            _owned = true;
            return true;
        }

        public void Restore()
        {
            _calls.Add("sysproxy-restore");
            _owned = false;
        }

        public void Recover()
        {
            _calls.Add("sysproxy-recover");
            _owned = false;
        }
    }

    internal sealed class FakeTimeZoneService : ITimeZoneService
    {
        private readonly List<string> _calls;
        private bool _enabled;

        public FakeTimeZoneService(List<string> calls)
        {
            _calls = calls;
        }

        public bool Enabled { get { return _enabled; } }

        public void SetEnabled(bool enabled)
        {
            _calls.Add("tz-set");
            _enabled = enabled;
        }

        public void Recover() { _calls.Add("tz-recover"); }
        public void Apply(string iana) { _calls.Add("tz-apply"); }
        public void Restore() { _calls.Add("tz-restore"); }
    }

    internal sealed class FakeAutostartService : IAutostartService
    {
        private readonly List<string> _calls;

        public FakeAutostartService(List<string> calls)
        {
            _calls = calls;
        }

        public bool IsEnabled() { return false; }
        public bool Enable() { _calls.Add("autostart-enable"); return true; }
        public bool Disable() { _calls.Add("autostart-disable"); return true; }
        public void RefreshPath() { _calls.Add("autostart-refresh"); }
    }

    internal sealed class FakeRunner : IProcessRunner
    {
        private readonly int _code;
        private readonly string _output;

        public int Calls;
        public string LastFile = "";
        public string LastArgs = "";

        public FakeRunner(int code, string output)
        {
            _code = code;
            _output = output;
        }

        public ProcessResult Run(string file, string arguments)
        {
            Calls++;
            LastFile = file;
            LastArgs = arguments;
            ProcessResult result = new ProcessResult();
            result.Code = _code;
            result.Output = _output;
            return result;
        }
    }

    internal sealed class FakeTzUtil : ITzUtil
    {
        public string CurrentId;

        public FakeTzUtil(string currentId) { CurrentId = currentId; }

        public string Current() { return CurrentId; }

        public bool Set(string windowsId)
        {
            CurrentId = windowsId;
            return true;
        }
    }

    internal sealed class FakeRegistryStore : IRegistryStore
    {
        private readonly Dictionary<string, object> _values = new Dictionary<string, object>();
        private int _writes;

        public int FailOnWriteNumber = 0;

        public FakeRegistryStore()
        {
            _values["ProxyEnable"] = 0;
            _values["ProxyServer"] = "";
            _values["ProxyOverride"] = "";
        }

        public object Read(string name)
        {
            object value;
            return _values.TryGetValue(name, out value) ? value : null;
        }

        public void Write(string name, object value)
        {
            _writes++;
            if (FailOnWriteNumber > 0 && _writes == FailOnWriteNumber)
                throw new InvalidOperationException("registry write failed");
            _values[name] = value;
        }

        public void Delete(string name)
        {
            _values.Remove(name);
        }
    }

    internal sealed class ThrowingEngine : IKillSwitchEngine
    {
        public void Enable(IReadOnlyList<WfpFilterSpec> filters)
        {
            throw new InvalidOperationException("engine failure");
        }

        public void Disable() { }
    }

    internal sealed class FakeIpClient : IIpClient
    {
        public int Calls;
        private readonly IpInfo _info;
        private readonly Exception _error;

        public FakeIpClient(IpInfo info) { _info = info; }
        public FakeIpClient(Exception error) { _error = error; }

        public IpInfo Fetch(string proxyUrl)
        {
            Calls++;
            if (_error != null)
                throw _error;
            return _info;
        }
    }

    internal sealed class FakePing : IPingService
    {
        public int Calls;
        private readonly double? _value;

        public FakePing(double? value) { _value = value; }

        public double? Measure()
        {
            Calls++;
            return _value;
        }
    }

    internal sealed class FakePanel : IPanelSink
    {
        public int Renders;
        public void Render(AppState state) { Renders++; }
    }

    internal sealed class FakeTray : ITraySink
    {
        public int IconSets;
        public Icon LastIcon;
        public string LastTooltip = "";
        public void SetIcon(Icon icon) { IconSets++; LastIcon = icon; }
        public void SetTooltip(string text) { LastTooltip = text; }
    }
}
