using System;
using System.IO;
using System.Text;

namespace IPTray.System
{
    public static class Log
    {
        private static readonly object Gate = new object();
        private static string _path;
        private static int _maxBytes = 200000;
        private static int _backups = 1;

        public static void Init(string path, int maxBytes = 200000, int backups = 1)
        {
            lock (Gate)
            {
                _path = path;
                _maxBytes = maxBytes;
                _backups = backups;
            }
        }

        public static void Error(string message, Exception ex = null)
        {
            lock (Gate)
            {
                if (string.IsNullOrEmpty(_path))
                    return;
                try
                {
                    string line = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " ERROR " + (message ?? "");
                    if (ex != null)
                        line += " " + ex;
                    line += Environment.NewLine;

                    string directory = Path.GetDirectoryName(_path);
                    if (!string.IsNullOrEmpty(directory))
                        Directory.CreateDirectory(directory);

                    if (File.Exists(_path) && new FileInfo(_path).Length + line.Length > _maxBytes)
                        Rotate();

                    File.AppendAllText(_path, line, new UTF8Encoding(false));
                }
                catch
                {
                }
            }
        }

        private static void Rotate()
        {
            if (_backups <= 0)
            {
                File.Delete(_path);
                return;
            }
            if (File.Exists(_path + ".1"))
                File.Delete(_path + ".1");
            File.Move(_path, _path + ".1");
        }
    }
}
