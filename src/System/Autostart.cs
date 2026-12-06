using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Security;
using System.Security.Principal;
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

        public static string InstalledExePath
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "Programs", "IPTrayNext", "IPTrayNext.exe");
            }
        }

        public static bool IsInstalledPath(string exePath)
        {
            if (string.IsNullOrEmpty(exePath))
                return false;
            try
            {
                return string.Equals(
                    Path.GetFullPath(exePath),
                    Path.GetFullPath(InstalledExePath),
                    StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return false;
            }
        }

        public bool IsEnabled()
        {
            ProcessResult result = _runner.Run(Schtasks(), "/Query /TN " + _taskName);
            return result.Code == 0;
        }

        public bool Enable()
        {
            string xmlPath = Path.Combine(
                Path.GetTempPath(),
                "iptray-autostart-" + Guid.NewGuid().ToString("N") + ".xml");
            try
            {
                File.WriteAllText(
                    xmlPath,
                    BuildTaskXml(_taskName, _exePath, CurrentUserId()),
                    Encoding.Unicode);
                ProcessResult result = _runner.Run(
                    Schtasks(),
                    "/Create /TN \"" + _taskName + "\" /XML \"" + xmlPath + "\" /F");
                return result.Code == 0;
            }
            catch
            {
                return false;
            }
            finally
            {
                try { File.Delete(xmlPath); }
                catch { }
            }
        }

        public bool Disable()
        {
            ProcessResult result = _runner.Run(Schtasks(), "/Delete /TN " + _taskName + " /F");
            return result.Code == 0;
        }

        public void RefreshPath()
        {
            // A build launched from the project folder must not hijack the
            // autostart entry that belongs to the installed copy.
            if (!IsInstalledPath(_exePath))
                return;
            if (IsEnabled())
                Enable();
        }

        public static string BuildTaskXml(string taskName, string exePath, string userId)
        {
            string task = Escape(taskName);
            string exe = Escape(exePath);
            string user = Escape(userId);
            StringBuilder xml = new StringBuilder();
            xml.AppendLine("<?xml version=\"1.0\" encoding=\"UTF-16\"?>");
            xml.AppendLine("<Task version=\"1.2\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\">");
            xml.AppendLine("  <RegistrationInfo>");
            xml.AppendLine("    <Author>" + user + "</Author>");
            xml.AppendLine("    <URI>\\" + task + "</URI>");
            xml.AppendLine("  </RegistrationInfo>");
            xml.AppendLine("  <Principals>");
            xml.AppendLine("    <Principal id=\"Author\">");
            xml.AppendLine("      <UserId>" + user + "</UserId>");
            xml.AppendLine("      <LogonType>InteractiveToken</LogonType>");
            xml.AppendLine("      <RunLevel>HighestAvailable</RunLevel>");
            xml.AppendLine("    </Principal>");
            xml.AppendLine("  </Principals>");
            xml.AppendLine("  <Settings>");
            xml.AppendLine("    <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>");
            xml.AppendLine("    <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>");
            xml.AppendLine("    <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>");
            xml.AppendLine("    <StartWhenAvailable>true</StartWhenAvailable>");
            xml.AppendLine("    <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>");
            xml.AppendLine("  </Settings>");
            xml.AppendLine("  <Triggers>");
            xml.AppendLine("    <LogonTrigger>");
            xml.AppendLine("      <Enabled>true</Enabled>");
            xml.AppendLine("      <UserId>" + user + "</UserId>");
            xml.AppendLine("    </LogonTrigger>");
            xml.AppendLine("  </Triggers>");
            xml.AppendLine("  <Actions Context=\"Author\">");
            xml.AppendLine("    <Exec>");
            xml.AppendLine("      <Command>" + exe + "</Command>");
            xml.AppendLine("      <Arguments>--autostart</Arguments>");
            xml.AppendLine("    </Exec>");
            xml.AppendLine("  </Actions>");
            xml.AppendLine("</Task>");
            return xml.ToString();
        }

        private static string Escape(string value)
        {
            return SecurityElement.Escape(value ?? "");
        }

        private static string CurrentUserId()
        {
            try
            {
                WindowsIdentity identity = WindowsIdentity.GetCurrent();
                if (identity != null && identity.User != null)
                    return identity.User.Value;
            }
            catch
            {
            }
            return Environment.UserDomainName + "\\" + Environment.UserName;
        }

        private static string Schtasks()
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "schtasks.exe");
        }
    }
}
