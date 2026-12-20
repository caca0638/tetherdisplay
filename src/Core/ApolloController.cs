using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.ServiceProcess;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace TetherDisplay.Core
{
    public sealed class ApolloController
    {
        private readonly string _rootDir;
        private const string ApolloConfigDir = @"C:\Program Files\Apollo\config";
        private static readonly string LastReportPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            "TetherDisplay",
            "last-run-report.json");

        public ApolloController(string rootDir)
        {
            _rootDir = rootDir;
        }

        public string GetInstallScriptPath()
        {
            return Path.Combine(_rootDir, "scripts", "install.ps1");
        }

        public string GetConnectScriptPath()
        {
            return Path.Combine(_rootDir, "scripts", "connect.ps1");
        }

        public string GetDependenciesScriptPath()
        {
            return Path.Combine(_rootDir, "scripts", "dependencies.ps1");
        }

        public string GetExpectedHostName()
        {
            try
            {
                string conf = Path.Combine(ApolloConfigDir, "sunshine.conf");
                if (File.Exists(conf))
                {
                    var m = Regex.Match(File.ReadAllText(conf), @"^\s*sunshine_name\s*=\s*(.+)$", RegexOptions.Multiline);
                    if (m.Success && !string.IsNullOrWhiteSpace(m.Groups[1].Value))
                        return m.Groups[1].Value.Trim();
                }
            }
            catch { }
            return Environment.MachineName;
        }

        public string GetVirtualDisplayProfileName()
        {
            try
            {
                string apps = Path.Combine(ApolloConfigDir, "apps.json");
                if (File.Exists(apps))
                {
                    string raw = File.ReadAllText(apps);
                    // Extract the app block that has "virtual-display": true
                    var blocks = Regex.Matches(raw, @"\{[^{}]*""virtual-display""\s*:\s*true[^{}]*\}", RegexOptions.Singleline | RegexOptions.IgnoreCase);
                    if (blocks.Count > 0)
                    {
                        var mName = Regex.Match(blocks[0].Value, @"""name""\s*:\s*""([^""]+)""");
                        if (mName.Success) return mName.Groups[1].Value;
                    }
                }
            }
            catch { }
            return "TetherDisplay";
        }

        public bool IsApolloSessionLogActive()
        {
            try
            {
                string logPath = Path.Combine(ApolloConfigDir, "sunshine.log");
                if (!File.Exists(logPath)) return false;

                // Read backwards in expanding tail windows (32 KB -> 256 KB -> 2 MB) so long active sessions don't lose CLIENT CONNECTED.
                using (var fs = new FileStream(logPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    long[] windows = { 32768, 262144, 2097152 };
                    foreach (long win in windows)
                    {
                        long readLen = Math.Min(fs.Length, win);
                        fs.Seek(-readLen, SeekOrigin.End);
                        byte[] buf = new byte[readLen];
                        int offset = 0;
                        while (offset < readLen)
                        {
                            int n = fs.Read(buf, offset, (int)(readLen - offset));
                            if (n <= 0) break;
                            offset += n;
                        }
                        string tail = System.Text.Encoding.UTF8.GetString(buf, 0, offset);
                        int lastConnect = tail.LastIndexOf("CLIENT CONNECTED", StringComparison.OrdinalIgnoreCase);
                        int lastDisconnect = tail.LastIndexOf("CLIENT DISCONNECTED", StringComparison.OrdinalIgnoreCase);
                        int lastVdaRemoved = tail.LastIndexOf("Virtual Display removed successfully", StringComparison.OrdinalIgnoreCase);
                        int lastStop = Math.Max(lastDisconnect, lastVdaRemoved);
                        if (lastConnect >= 0 || lastStop >= 0)
                        {
                            return lastConnect > lastStop && lastConnect >= 0;
                        }
                        if (readLen >= fs.Length) break;
                    }
                    return false;
                }
            }
            catch
            {
                return false;
            }
        }

        public ApolloStatus Inspect()
        {
            var st = new ApolloStatus();
            st.Installed = Directory.Exists(ApolloConfigDir);
            st.HostName = GetExpectedHostName();
            st.VirtualProfileName = GetVirtualDisplayProfileName();

            try
            {
                using (var sc = new ServiceController("ApolloService"))
                {
                    st.ServiceState = sc.Status.ToString();
                    st.Running = (sc.Status == ServiceControllerStatus.Running);
                }
            }
            catch
            {
                st.ServiceState = st.Installed ? "Stopped" : "NotInstalled";
                st.Running = false;
            }

            try
            {
                string conf = Path.Combine(ApolloConfigDir, "sunshine.conf");
                string apps = Path.Combine(ApolloConfigDir, "apps.json");
                bool confOk = File.Exists(conf) &&
                              File.ReadAllText(conf).IndexOf("dd_config_revert_on_disconnect = enabled", StringComparison.OrdinalIgnoreCase) >= 0;
                bool appsOk = File.Exists(apps) &&
                              File.ReadAllText(apps).IndexOf("\"terminate-on-pause\"", StringComparison.OrdinalIgnoreCase) >= 0;
                st.InstantDisconnectConfigured = confOk && appsOk;
            }
            catch
            {
                st.InstantDisconnectConfigured = false;
            }

            st.HasActiveStreamSession = st.Running && IsApolloSessionLogActive();
            st.SecondaryTaskbarHidden = IsSecondaryTaskbarHidden();
            return st;
        }

        public static bool IsSecondaryTaskbarHidden()
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", false))
                {
                    if (key == null) return false;
                    object val = key.GetValue("MMTaskbarEnabled");
                    return val != null && Convert.ToInt32(val) == 0;
                }
            }
            catch
            {
                return false;
            }
        }

        public static bool ToggleSecondaryTaskbar()
        {
            bool currentlyHidden = IsSecondaryTaskbarHidden();
            int newVal = currentlyHidden ? 1 : 0;
            using (var key = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced"))
            {
                if (key != null) key.SetValue("MMTaskbarEnabled", newVal, RegistryValueKind.DWord);
            }
            return newVal == 0;
        }

        public ActionResult RunInstallAndRepairElevated(string targetAdapterName)
        {
            string args = "-Encoder auto -NoPause";
            if (!string.IsNullOrWhiteSpace(targetAdapterName))
            {
                args += " -AdapterName \"" + targetAdapterName.Replace("\"", "") + "\"";
            }
            return RunElevatedInstallScript(args, false);
        }

        public ActionResult RunRevertAllElevated()
        {
            return RunElevatedInstallScript("-RevertAll -NoPause", true);
        }

        private ActionResult RunElevatedInstallScript(string extraArgs, bool isRevert)
        {
            string scriptPath = GetInstallScriptPath();
            if (!File.Exists(scriptPath))
            {
                return new ActionResult
                {
                    Success = false,
                    Message = "install.ps1 bulunamadı / not found: " + scriptPath
                };
            }

            string userBackupPath = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "TetherDisplay",
                "user-backup.json");

            string downloadsPath = AdbClient.GetManagedDownloadsDir();
            string runId = Guid.NewGuid().ToString("N");
            DateTime startUtc = DateTime.UtcNow;
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = "powershell.exe",
                    Arguments = "-NoProfile -ExecutionPolicy Bypass -File \"" + scriptPath + "\" -SkipUserPrefs -RunId \"" + runId + "\" -DownloadsPath \"" + downloadsPath + "\" " + extraArgs,
                    Verb = "runas",
                    UseShellExecute = true
                };

                using (var proc = Process.Start(psi))
                {
                    if (proc == null)
                    {
                        return new ActionResult { Success = false, Message = "Elevated process could not start." };
                    }
                    proc.WaitForExit();

                    bool reportSucceeded;
                    string summary = ReadLastReport(LastReportPath, startUtc, proc.ExitCode, isRevert, runId, out reportSucceeded);
                    string hkcuError = "";

                    // Apply/revert HKCU in the real logged-in user hive ONLY after UAC was approved and correlated report confirms full success!
                    if (proc.ExitCode == 0 && reportSucceeded)
                    {
                        hkcuError = ApplyOrRestoreCurrentUserPrefs(userBackupPath, isRevert);
                        if (!string.IsNullOrEmpty(hkcuError))
                        {
                            summary += " | " + hkcuError;
                        }
                    }

                    return new ActionResult
                    {
                        Success = (proc.ExitCode == 0 && reportSucceeded && string.IsNullOrEmpty(hkcuError)),
                        Message = summary
                    };
                }
            }
            catch (Win32Exception wex)
            {
                if (wex.NativeErrorCode == 1223) // ERROR_CANCELLED
                {
                    return new ActionResult
                    {
                        Success = false,
                        Message = Strings.CurrentLang == "tr"
                            ? "UAC onayı iptal edildi — hiçbir sistem veya kullanıcı ayarı değiştirilmedi."
                            : "UAC approval was cancelled — no system or user settings were modified."
                    };
                }
                return new ActionResult { Success = false, Message = "Win32 error (" + wex.NativeErrorCode + "): " + wex.Message };
            }
            catch (Exception ex)
            {
                return new ActionResult { Success = false, Message = "Script error: " + ex.Message };
            }
        }

        private string ApplyOrRestoreCurrentUserPrefs(string userBackupPath, bool isRevert)
        {
            string mode = isRevert ? "-RestoreTaskbar" : "-ApplyUserPrefs";
            var psi = new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = "-NoProfile -ExecutionPolicy Bypass -File \"" + GetInstallScriptPath() +
                            "\" " + mode + " -UserBackupPath \"" + userBackupPath + "\"",
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardError = true
            };
            try
            {
                using (var process = Process.Start(psi))
                {
                    if (process == null) return "Could not start the user preferences script.";
                    var stderr = process.StandardError.ReadToEndAsync();
                    if (!process.WaitForExit(15000))
                    {
                        try { process.Kill(); } catch (InvalidOperationException) { }
                        return "User preferences timed out.";
                    }
                    if (process.ExitCode != 0)
                    {
                        string detail = stderr.Wait(1000) ? stderr.Result.Trim() : "";
                        return "User preferences failed (exit " + process.ExitCode + "). " + detail;
                    }
                }
                return "";
            }
            catch (Exception ex)
            {
                return "User preferences failed: " + ex.Message;
            }
        }

        private sealed class RunReport
        {
            public string RunId { get; set; }
            public string Mode { get; set; }
            public string Status { get; set; }
            public string SelectedAdapter { get; set; }
            public RunStep[] FailedSteps { get; set; }
        }

        private sealed class RunStep
        {
            public string Step { get; set; }
            public string Detail { get; set; }
        }

        public static string ReadLastReport(string reportPath, DateTime startUtc, int exitCode, bool isRevert, string expectedRunId, out bool reportSucceeded)
        {
            string expectedMode = isRevert ? "Revert" : "Install";
            string operation = isRevert ? "Revert" : "Install/Repair";
            reportSucceeded = false;
            try
            {
                if (!File.Exists(reportPath) || File.GetLastWriteTimeUtc(reportPath) < startUtc.AddSeconds(-2))
                    return string.Format("{0} -> no current report (exit code: {1}).", operation, exitCode);

                var serializer = new System.Web.Script.Serialization.JavaScriptSerializer();
                var report = serializer.Deserialize<RunReport>(File.ReadAllText(reportPath));
                if (report == null || string.IsNullOrEmpty(expectedRunId) ||
                    !string.Equals(report.RunId, expectedRunId, StringComparison.Ordinal) ||
                    !string.Equals(report.Mode, expectedMode, StringComparison.Ordinal) ||
                    report.FailedSteps == null)
                    return string.Format("{0} -> incomplete or unrelated report (exit code: {1}).", operation, exitCode);

                reportSucceeded = exitCode == 0 && report.Status == "Succeeded" && report.FailedSteps.Length == 0;
                string summary = operation + " -> " + (exitCode != 0 && report.Status == "Succeeded" ? "Failed" : report.Status);
                if (!string.IsNullOrEmpty(report.SelectedAdapter)) summary += " | Adapter: " + report.SelectedAdapter;
                foreach (var step in report.FailedSteps)
                {
                    if (step != null) summary += " | " + step.Step + ": " + step.Detail;
                }
                return summary;
            }
            catch (Exception ex)
            {
                return string.Format("{0} -> report read error (exit code: {1}): {2}", operation, exitCode, ex.Message);
            }
        }

        public static void OpenWindowsDisplaySettings()
        {
            try { Process.Start(new ProcessStartInfo("ms-settings:display") { UseShellExecute = true }); } catch { }
        }

        public static void OpenApolloWebUi(bool pinTab)
        {
            string url = pinTab ? "https://localhost:47990/pin" : "https://localhost:47990";
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { }
        }
    }
}
