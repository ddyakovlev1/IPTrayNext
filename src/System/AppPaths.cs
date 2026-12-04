using System;
using System.IO;

namespace IPTray.System
{
    public sealed class AppPaths
    {
        public AppPaths(string root)
        {
            Root = root;
        }

        public string Root { get; private set; }

        public string SettingsPath
        {
            get { return Path.Combine(Root, "settings.json"); }
        }

        public string LogPath
        {
            get { return Path.Combine(Root, "iptray.log"); }
        }

        public string FlagsDir
        {
            get { return Path.Combine(Root, "flags"); }
        }

        public string GeoPath
        {
            get { return Path.Combine(Root, "geo", "ru.zone"); }
        }

        public string AutostartMarker
        {
            get { return Path.Combine(Root, "autostart_initialized"); }
        }

        public static AppPaths Default
        {
            get
            {
                return new AppPaths(Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "IPTrayNext"));
            }
        }

        public void EnsureDirectories()
        {
            Directory.CreateDirectory(Root);
            Directory.CreateDirectory(FlagsDir);
            Directory.CreateDirectory(Path.Combine(Root, "geo"));
        }
    }
}
