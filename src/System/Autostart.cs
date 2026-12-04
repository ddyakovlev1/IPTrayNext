using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;

namespace IPTray.System
{
    public sealed class ProcessResult
    {
        public int Code;
        public string Output = "";
    }

    public interface IProcessRunner
    {
        ProcessResult Run(string file, string arguments);
    }

    public sealed class ProcessRunner : IProcessRunner
    {
        public ProcessResult Run(string file, string arguments)
        {
            ProcessResult result = new ProcessResult();
            try
            {
                ProcessStartInfo info = new ProcessStartInfo();
                info.FileName = file;
                info.Arguments = arguments;
                info.UseShellExecute = false;
                info.CreateNoWindow = true;
                info.RedirectStandardOutput = true;
                info.RedirectStandardError = true;
                try
                {
                    Encoding encoding = Encoding.GetEncoding(CultureInfo.CurrentCulture.TextInfo.OEMCodePage);
                    info.StandardOutputEncoding = encoding;
                    info.StandardErrorEncoding = encoding;
                }
                catch
                {
                }

                using (Process process = Process.Start(info))
                {
                    if (process == null)
                        return result;
                    string output = process.StandardOutput.ReadToEnd();
                    string error = process.StandardError.ReadToEnd();
                    if (!process.WaitForExit(5000))
                    {
                        try { process.Kill(); }
                        catch { }
                        result.Code = -1;
                        result.Output = output + error;
                        return result;
                    }
                    result.Code = process.ExitCode;
                    result.Output = output + error;
                }
            }
            catch (Exception ex)
            {
                result.Code = -1;
                result.Output = ex.Message;
            }
            return result;
        }
    }

    public sealed class Autostart
    {
        private readonly IProcessRunner _runner;
        private readonly string _taskName;
        private readonly string _exePath;

        public Autostart(IProcessRunner runner, string taskName, string exePath)
        {
            _runner = runner;
            _taskName = taskName;
            _exePath = exePath;
        }

        public string TaskName { get { return _taskName; } }
        public string ExePath { get { return _exePath; } }

        public bool IsEnabled()
        {
            ProcessResult result = _runner.Run(Schtasks(), "/Query /TN " + _taskName);
            return result.Code == 0;
        }

        public bool Enable()
        {
            ProcessResult result = _runner.Run(Schtasks(), BuildCreateArgs(_taskName, _exePath));
            return result.Code == 0;
        }

        public bool Disable()
        {
            ProcessResult result = _runner.Run(Schtasks(), "/Delete /TN " + _taskName + " /F");
            return result.Code == 0;
        }

        public void RefreshPath()
        {
            if (IsEnabled())
                Enable();
        }

        public static string BuildCreateArgs(string taskName, string exePath)
        {
            return "/Create /TN " + taskName +
                   " /TR \"\\\"" + exePath + "\\\" --autostart\"" +
                   " /SC ONLOGON /RL HIGHEST /F";
        }

        private static string Schtasks()
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "schtasks.exe");
        }
    }
}
