using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;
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

            if (HasArg(args, "--gallery"))
            {
                Application.Run(new GalleryForm());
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
                Application.Run(new AppContext(settings));
            }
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
