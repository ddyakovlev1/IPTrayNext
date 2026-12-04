using System;
using System.Diagnostics;
using System.IO;
using System.Text;

namespace IPTray.System
{
    public interface ITzUtil
    {
        string Current();
        bool Set(string windowsId);
    }

    public sealed class TzUtil : ITzUtil
    {
        public string Current()
        {
            return Run("/g").Trim();
        }

        public bool Set(string windowsId)
        {
            try
            {
                Run("/s \"" + windowsId + "\"");
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static string Run(string arguments)
        {
            string exe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "tzutil.exe");
            ProcessStartInfo info = new ProcessStartInfo();
            info.FileName = exe;
            info.Arguments = arguments;
            info.UseShellExecute = false;
            info.CreateNoWindow = true;
            info.RedirectStandardOutput = true;
            info.RedirectStandardError = true;
            info.StandardOutputEncoding = Encoding.ASCII;
            info.StandardErrorEncoding = Encoding.ASCII;

            using (Process process = Process.Start(info))
            {
                if (process == null)
                    throw new InvalidOperationException("tzutil не запустился");
                string output = process.StandardOutput.ReadToEnd();
                string error = process.StandardError.ReadToEnd();
                if (!process.WaitForExit(5000))
                {
                    try { process.Kill(); }
                    catch { }
                    throw new InvalidOperationException("tzutil не ответил");
                }
                if (process.ExitCode != 0)
                    throw new InvalidOperationException(
                        string.IsNullOrEmpty(error) ? "tzutil вернул код " + process.ExitCode : error.Trim());
                return output;
            }
        }
    }

    public sealed class TimeZoneController
    {
        private readonly TimeZoneSettings _settings;
        private readonly Action _save;
        private readonly ITzUtil _tz;
        private readonly Func<DateTime> _nowUtc;

        public TimeZoneController(TimeZoneSettings settings, Action save, ITzUtil tz, Func<DateTime> nowUtc)
        {
            _settings = settings;
            _save = save;
            _tz = tz;
            _nowUtc = nowUtc;
        }

        public bool Enabled
        {
            get { return _settings.Enabled; }
        }

        public DateTime NowUtc
        {
            get { return _nowUtc(); }
        }

        public void SetEnabled(bool enabled)
        {
            if (_settings.Enabled == enabled)
                return;
            _settings.Enabled = enabled;
            _save();
            if (!enabled)
                Restore();
        }

        public void Apply(string iana)
        {
            if (!_settings.Enabled)
                return;

            string target = TzMap.WindowsId(iana);
            if (string.IsNullOrEmpty(target))
                return;

            string current;
            try { current = _tz.Current(); }
            catch { return; }

            if (_settings.Owned && current != _settings.Applied)
            {
                // The user changed the zone by hand: stop owning it instead of
                // overwriting their choice on the next IP update.
                Clear();
                _save();
                return;
            }

            if (target == current)
                return;

            if (_settings.Owned && target == _settings.Backup)
            {
                Restore();
                return;
            }

            string backup = _settings.Backup;
            string backupIana = _settings.BackupIana;
            if (!_settings.Owned)
            {
                backup = current;
                backupIana = TzMap.IanaFor(current);
            }

            if (!_tz.Set(target))
                return;

            _settings.Owned = true;
            _settings.Backup = backup ?? "";
            _settings.BackupIana = backupIana ?? "";
            _settings.Applied = target;
            _save();
        }

        public void Restore()
        {
            if (!_settings.Owned)
                return;

            string current = null;
            try { current = _tz.Current(); }
            catch { current = null; }

            if (!string.IsNullOrEmpty(_settings.Backup) && current == _settings.Applied)
            {
                try { _tz.Set(_settings.Backup); }
                catch { }
            }

            Clear();
            _save();
        }

        public void Recover()
        {
            if (!_settings.Owned)
                return;

            string current = null;
            try { current = _tz.Current(); }
            catch { current = null; }

            if (current == _settings.Applied)
            {
                Restore();
                return;
            }

            Clear();
            _save();
        }

        public string RealIana()
        {
            if (_settings.Owned)
                return _settings.BackupIana;

            try
            {
                return TzMap.IanaFor(_tz.Current());
            }
            catch
            {
                return null;
            }
        }

        private void Clear()
        {
            _settings.Owned = false;
            _settings.Applied = "";
            _settings.Backup = "";
            _settings.BackupIana = "";
        }
    }
}
