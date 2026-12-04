using System.Drawing;
using System.IO;
using System.Linq;
using IPTray;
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
    }
}
