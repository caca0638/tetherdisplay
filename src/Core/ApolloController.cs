using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.ServiceProcess;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace TetherDisplay.Core
{
    public sealed class ApolloController
    {
        public const string AppVersion = BuildMetadata.Version;

        private readonly string _rootDir;
        private const string ApolloConfigDir = @"C:\Program Files\Apollo\config";
        private static readonly string LastReportPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            "TetherDisplay",
            "last-run-report.json");

        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
        private static extern uint CM_Locate_DevNodeW(out uint pdnDevInst, string pDeviceID, uint ulFlags);

        [DllImport("cfgmgr32.dll")]
        private static extern uint CM_Get_DevNode_Status(out uint pulStatus, out uint pulProblemNumber, uint dnDevInst, uint ulFlags);

        public ApolloController(string rootDir)
        {
            _rootDir = rootDir;
        }

        public bool IsManifestPresent()
        {
            try
            {
                return File.Exists(Path.Combine(_rootDir, "dependency-hashes.json"));
            }
            catch
            {
                return false;
            }
        }

        private const uint DN_HAS_PROBLEM = 0x00000400;

        private static readonly HashSet<string> AllowedInstallSteps = new HashSet<string>(StringComparer.Ordinal)
        {
            "Artemis",
            "PlatformTools",
            "ApolloInstall",
            "ApolloConfig",
            "UsbPower",
            "NetworkAdapter",
            "ApolloService",
            "ApolloDriver",
            "UserDisplayPrefs",
            "Power",
            "UsbHubPower"
        };

        public static List<string> GetSudoVdaInstanceIds()
        {
            var results = new List<string>();
            try
            {
                using (var rootKey = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\ROOT", false))
                {
                    if (rootKey == null) return results;
                    foreach (string className in rootKey.GetSubKeyNames())
                    {
                        try
                        {
                            using (var parent = rootKey.OpenSubKey(className, false))
                            {
                                if (parent == null) continue;
                                foreach (string subName in parent.GetSubKeyNames())
                                {
                                    try
                                    {
                                        using (var devKey = parent.OpenSubKey(subName, false))
                                        {
                                            if (devKey == null) continue;
                                            object rawHw = devKey.GetValue("HardwareID");
                                            bool matched = false;
                                            var hwArray = rawHw as string[];
                                            if (hwArray != null)
                                            {
                                                foreach (string hw in hwArray)
                                                {
                                                    if (!string.IsNullOrWhiteSpace(hw) &&
                                                        string.Equals(hw.Trim(), @"ROOT\SUDOMAKER\SUDOVDA", StringComparison.OrdinalIgnoreCase))
                                                    {
                                                        matched = true;
                                                        break;
                                                    }
                                                }
                                            }
                                            else
                                            {
                                                var hwStr = rawHw as string;
                                                if (!string.IsNullOrWhiteSpace(hwStr) &&
                                                    string.Equals(hwStr.Trim(), @"ROOT\SUDOMAKER\SUDOVDA", StringComparison.OrdinalIgnoreCase))
                                                {
                                                    matched = true;
                                                }
                                            }

                                            if (matched)
                                            {
                                                results.Add(@"ROOT\" + className + "\\" + subName);
                                            }
                                        }
                                    }
                                    catch { }
                                }
                            }
                        }
                        catch { }
                    }
                }
            }
            catch { }
            return results;
        }

        public static void InspectSudoVda(out bool present, out int errorCode)
        {
            present = false;
            errorCode = -1;
            try
            {
                foreach (string instanceId in GetSudoVdaInstanceIds())
                {
                    uint devInst;
                    if (CM_Locate_DevNodeW(out devInst, instanceId, 0) != 0)
                        continue;

                    uint status;
                    uint problemNumber;
                    if (CM_Get_DevNode_Status(out status, out problemNumber, devInst, 0) != 0)
                        continue;

                    present = true;
                    if ((status & DN_HAS_PROBLEM) == 0)
                    {
                        errorCode = 0;
                        return;
                    }

                    int code = problemNumber > 0 ? (int)problemNumber : 1;
                    if (errorCode < 0 || code < errorCode)
                    {
                        errorCode = code;
                    }
                }
            }
            catch { }
        }

        public static bool EvaluateSudoVdaDevice(bool present, int configManagerErrorCode)
        {
            return present && configManagerErrorCode == 0;
        }

        public static bool IsStep1Ready(ApolloStatus apollo)
        {
            return apollo != null &&
                   apollo.Installed &&
                   apollo.Running &&
                   apollo.InstantDisconnectConfigured &&
                   EvaluateSudoVdaDevice(apollo.SudoVdaPresent, apollo.SudoVdaErrorCode);
        }

        public static bool IsStep2Ready(UsbNetworkStatus usb, bool isSubnetMismatch)
        {
            return usb != null &&
                   usb.Found &&
                   !usb.IsApipa &&
                   !usb.IsLinkStalled &&
                   !usb.MultipleAdaptersDetected &&
                   !string.IsNullOrEmpty(usb.IpAddress) &&
                   !isSubnetMismatch;
        }

        public static bool EvaluateSessionLogText(string logContent)
        {
            if (string.IsNullOrEmpty(logContent)) return false;

            int lastConnect = logContent.LastIndexOf("CLIENT CONNECTED", StringComparison.OrdinalIgnoreCase);
            int lastDisconnect = logContent.LastIndexOf("CLIENT DISCONNECTED", StringComparison.OrdinalIgnoreCase);
            int lastVdaRemoved = logContent.LastIndexOf("Virtual Display removed successfully", StringComparison.OrdinalIgnoreCase);
            int lastUiStart = logContent.LastIndexOf("Configuration UI available at", StringComparison.OrdinalIgnoreCase);
            int lastMdnsStart = logContent.LastIndexOf("Registered Apollo mDNS service", StringComparison.OrdinalIgnoreCase);

            int lastStop = Math.Max(Math.Max(lastDisconnect, lastVdaRemoved), Math.Max(lastUiStart, lastMdnsStart));
            if (lastConnect >= 0 || lastStop >= 0)
            {
                return lastConnect > lastStop && lastConnect >= 0;
            }
            return false;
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
            string logPath = Path.Combine(ApolloConfigDir, "sunshine.log");
            for (int attempt = 0; attempt < 2; attempt++)
            {
                try
                {
                    if (!File.Exists(logPath)) return false;

                    // Include FileShare.Delete so Apollo can rotate sunshine.log without sharing violations.
                    using (var fs = new FileStream(logPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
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
                            int lastUiStart = tail.LastIndexOf("Configuration UI available at", StringComparison.OrdinalIgnoreCase);
                            int lastMdnsStart = tail.LastIndexOf("Registered Apollo mDNS service", StringComparison.OrdinalIgnoreCase);
                            int lastStop = Math.Max(Math.Max(lastDisconnect, lastVdaRemoved), Math.Max(lastUiStart, lastMdnsStart));
                            if (lastConnect >= 0 || lastStop >= 0)
                            {
                                return EvaluateSessionLogText(tail);
                            }
                            if (readLen >= fs.Length) break;
                        }
                        return false;
                    }
                }
                catch (IOException)
                {
                    if (attempt == 0)
                    {
                        System.Threading.Thread.Sleep(100);
                        continue;
                    }
                    return false;
                }
                catch
                {
                    return false;
                }
            }
            return false;
        }

        public static int ParseLanEncryptionMode(string confContent)
        {
            if (string.IsNullOrEmpty(confContent)) return 0;
            // Apollo 0.4.6 uses the first assignment when a key appears more than once.
            var match = Regex.Match(confContent, @"^\s*lan_encryption_mode\s*=\s*(\d+)", RegexOptions.Multiline | RegexOptions.IgnoreCase);
            if (match.Success)
            {
                int val;
                if (int.TryParse(match.Groups[1].Value, out val) && val >= 0)
                    return val;
            }
            return 0;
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
                string confText = File.Exists(conf) ? File.ReadAllText(conf) : "";
                bool confOk = confText.IndexOf("dd_config_revert_on_disconnect = enabled", StringComparison.OrdinalIgnoreCase) >= 0;
                bool appsOk = File.Exists(apps) &&
                              File.ReadAllText(apps).IndexOf("\"terminate-on-pause\"", StringComparison.OrdinalIgnoreCase) >= 0;
                st.InstantDisconnectConfigured = confOk && appsOk;
                st.LanEncryptionMode = ParseLanEncryptionMode(confText);
            }
            catch
            {
                st.InstantDisconnectConfigured = false;
                st.LanEncryptionMode = null;
            }

            st.HasActiveStreamSession = st.Running && IsApolloSessionLogActive();
            st.SecondaryTaskbarHidden = IsSecondaryTaskbarHidden();
            bool vdaPresent;
            int vdaErrorCode;
            InspectSudoVda(out vdaPresent, out vdaErrorCode);
            st.SudoVdaPresent = vdaPresent;
            st.SudoVdaErrorCode = vdaErrorCode;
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

        public void ReadCurrentApolloConfigFiles(out string confContent, out string appsJsonContent)
        {
            confContent = "";
            appsJsonContent = "";
            try
            {
                string confPath = Path.Combine(ApolloConfigDir, "sunshine.conf");
                if (File.Exists(confPath)) confContent = File.ReadAllText(confPath, Encoding.UTF8);
            }
            catch { }
            try
            {
                string appsPath = Path.Combine(ApolloConfigDir, "apps.json");
                if (File.Exists(appsPath)) appsJsonContent = File.ReadAllText(appsPath, Encoding.UTF8);
            }
            catch { }
        }

        public ActionResult RunInstallAndRepairElevated(string targetAdapterName)
        {
            return RunInstallAndRepairElevated(targetAdapterName, null);
        }

        public ActionResult RunInstallAndRepairElevated(string targetAdapterName, ApolloManagedOptions options)
        {
            string args;
            if (options != null)
            {
                string err;
                if (!ApolloConfigPlanner.ValidateOptions(options, out err))
                {
                    return new ActionResult { Success = false, Message = err };
                }
                args = ApolloConfigPlanner.BuildInstallScriptArgs(options) + " -NoPause";
            }
            else
            {
                args = "-Encoder auto -NoPause";
            }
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

        public ActionResult RunResetUsbLinkElevated(string targetAdapterName)
        {
            if (string.IsNullOrWhiteSpace(targetAdapterName))
            {
                return new ActionResult
                {
                    Success = false,
                    Message = Strings.CurrentLang == "tr"
                        ? "USB hattını yenilemek için doğrulanmış bir USB ağ adaptörü gerekli."
                        : "A verified USB network adapter is required to reset the USB link."
                };
            }

            string scriptPath = GetInstallScriptPath();
            if (!File.Exists(scriptPath))
            {
                return new ActionResult
                {
                    Success = false,
                    Message = "install.ps1 bulunamadı / not found: " + scriptPath
                };
            }

            string runId = Guid.NewGuid().ToString("N");
            DateTime startUtc = DateTime.UtcNow;
            string safeAdapter = targetAdapterName.Replace("\"", "");
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = "powershell.exe",
                    Arguments = "-NoProfile -ExecutionPolicy Bypass -File \"" + scriptPath +
                                "\" -ResetUsbLink -AdapterName \"" + safeAdapter + "\" -RunId \"" + runId + "\" -NoPause",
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
                    string opLabel = Strings.CurrentLang == "tr" ? "USB Hattı Yenileme" : "USB Link Reset";
                    string summary = ReadLastReportForMode(LastReportPath, startUtc, proc.ExitCode, "UsbReset", opLabel, runId, out reportSucceeded);
                    return new ActionResult
                    {
                        Success = (proc.ExitCode == 0 && reportSucceeded),
                        Message = summary
                    };
                }
            }
            catch (Win32Exception wex)
            {
                if (wex.NativeErrorCode == 1223)
                {
                    return new ActionResult
                    {
                        Success = false,
                        Message = Strings.CurrentLang == "tr"
                            ? "UAC onayı iptal edildi — USB adaptörü yenilenmedi."
                            : "UAC approval was cancelled — USB adapter was not reset."
                    };
                }
                return new ActionResult { Success = false, Message = "Win32 error (" + wex.NativeErrorCode + "): " + wex.Message };
            }
            catch (Exception ex)
            {
                return new ActionResult { Success = false, Message = "Script error: " + ex.Message };
            }
        }

        public ActionResult RunSwitchUsbToDhcpElevated(string targetAdapterName)
        {
            if (string.IsNullOrWhiteSpace(targetAdapterName))
            {
                return new ActionResult
                {
                    Success = false,
                    Message = Strings.CurrentLang == "tr"
                        ? "DHCP'ye geçmek için doğrulanmış bir USB ağ adaptörü gerekli."
                        : "A verified USB network adapter is required to switch to DHCP."
                };
            }

            string scriptPath = GetInstallScriptPath();
            if (!File.Exists(scriptPath))
            {
                return new ActionResult
                {
                    Success = false,
                    Message = "install.ps1 bulunamadı / not found: " + scriptPath
                };
            }

            string runId = Guid.NewGuid().ToString("N");
            DateTime startUtc = DateTime.UtcNow;
            string safeAdapter = targetAdapterName.Replace("\"", "");
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = "powershell.exe",
                    Arguments = "-NoProfile -ExecutionPolicy Bypass -File \"" + scriptPath +
                                "\" -SwitchUsbToDhcp -AdapterName \"" + safeAdapter + "\" -RunId \"" + runId + "\" -NoPause",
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
                    string summary = ReadLastReportForMode(LastReportPath, startUtc, proc.ExitCode, "DhcpSwitch", "DHCP Switch", runId, out reportSucceeded);
                    return new ActionResult
                    {
                        Success = (proc.ExitCode == 0 && reportSucceeded),
                        Message = summary
                    };
                }
            }
            catch (Win32Exception wex)
            {
                if (wex.NativeErrorCode == 1223)
                {
                    return new ActionResult
                    {
                        Success = false,
                        Message = Strings.CurrentLang == "tr"
                            ? "UAC onayı iptal edildi — ağ ayarı değiştirilmedi."
                            : "UAC approval was cancelled — network settings were not modified."
                    };
                }
                return new ActionResult { Success = false, Message = "Win32 error (" + wex.NativeErrorCode + "): " + wex.Message };
            }
            catch (Exception ex)
            {
                return new ActionResult { Success = false, Message = "Script error: " + ex.Message };
            }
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
            return ReadLastReportForMode(reportPath, startUtc, exitCode, expectedMode, operation, expectedRunId, out reportSucceeded);
        }

        public static string ReadLastReportForMode(string reportPath, DateTime startUtc, int exitCode, string expectedMode, string operation, string expectedRunId, out bool reportSucceeded)
        {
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

        private static string[] AllowListFailedStepNames(IEnumerable<string> rawSteps)
        {
            var result = new List<string>();
            if (rawSteps == null) return result.ToArray();

            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (string raw in rawSteps)
            {
                if (string.IsNullOrWhiteSpace(raw)) continue;
                string trimmed = raw.Trim();
                string safe = AllowedInstallSteps.Contains(trimmed) ? trimmed : "Unknown";
                if (seen.Add(safe))
                {
                    result.Add(safe);
                }
            }
            return result.ToArray();
        }

        public static void ReadLastReportSummaryFields(out string status, out string[] failedSteps)
        {
            status = "None";
            failedSteps = new string[0];
            try
            {
                if (!File.Exists(LastReportPath)) return;
                var serializer = new System.Web.Script.Serialization.JavaScriptSerializer();
                var report = serializer.Deserialize<RunReport>(File.ReadAllText(LastReportPath));
                if (report == null) return;

                status = AllowListReportStatus(report.Status);
                if (report.FailedSteps != null && report.FailedSteps.Length > 0)
                {
                    var rawNames = new List<string>();
                    foreach (var step in report.FailedSteps)
                    {
                        if (step != null && !string.IsNullOrWhiteSpace(step.Step))
                        {
                            rawNames.Add(step.Step);
                        }
                    }
                    failedSteps = AllowListFailedStepNames(rawNames);
                }
            }
            catch
            {
                status = "Unknown";
                failedSteps = new string[0];
            }
        }

        private static string AllowListReportStatus(string raw)
        {
            if (string.Equals(raw, "Succeeded", StringComparison.Ordinal)) return "Succeeded";
            if (string.Equals(raw, "Failed", StringComparison.Ordinal)) return "Failed";
            if (string.Equals(raw, "Partial", StringComparison.Ordinal)) return "Partial";
            if (string.IsNullOrEmpty(raw) || string.Equals(raw, "None", StringComparison.Ordinal)) return "None";
            return "Unknown";
        }

        private static string AllowListServiceState(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "Unknown";
            string[] allowed = { "Running", "Stopped", "StartPending", "StopPending", "ContinuePending", "PausePending", "Paused", "NotInstalled", "Unknown" };
            foreach (string s in allowed)
            {
                if (string.Equals(raw, s, StringComparison.OrdinalIgnoreCase)) return s;
            }
            return "Unknown";
        }

        private static string SanitizeSafeToken(string raw, string fallback, int maxLen)
        {
            if (string.IsNullOrWhiteSpace(raw)) return fallback;
            string clean = Regex.Replace(raw, @"[^A-Za-z0-9_ .-]", "").Trim();
            if (clean.Length > maxLen) clean = clean.Substring(0, maxLen).Trim();
            return string.IsNullOrEmpty(clean) ? fallback : clean;
        }

        public static string BuildSafeDiagnosticsReport(
            SystemSnapshot snapshot,
            string appVersion,
            string osVersion,
            string lastReportStatus,
            string[] lastFailedSteps,
            bool manifestPresent)
        {
            var sb = new StringBuilder();
            sb.AppendLine("TetherDisplay Diagnostics (Zero-PII)");
            sb.AppendLine("AppVersion: " + SanitizeSafeToken(appVersion, AppVersion, 24));
            sb.AppendLine("OS: " + SanitizeSafeToken(osVersion, "Unknown", 64));

            var apollo = snapshot != null ? snapshot.Apollo : null;
            if (apollo != null)
            {
                sb.AppendLine(string.Format(
                    "Apollo: Installed={0}, Running={1}, ServiceState={2}, InstantDisconnect={3}, LanEncryption={4}",
                    apollo.Installed,
                    apollo.Running,
                    AllowListServiceState(apollo.ServiceState),
                    apollo.InstantDisconnectConfigured,
                    apollo.LanEncryptionMode.HasValue ? apollo.LanEncryptionMode.Value.ToString() : "0"));
                sb.AppendLine(string.Format(
                    "SudoVDA: Present={0}, ErrorCode={1}, Healthy={2}",
                    apollo.SudoVdaPresent,
                    apollo.SudoVdaErrorCode,
                    EvaluateSudoVdaDevice(apollo.SudoVdaPresent, apollo.SudoVdaErrorCode)));
            }
            else
            {
                sb.AppendLine("Apollo: Installed=False, Running=False, ServiceState=Unknown, InstantDisconnect=False, LanEncryption=Unknown");
                sb.AppendLine("SudoVDA: Present=False, ErrorCode=-1, Healthy=False");
            }

            if (snapshot != null)
            {
                string vdaDisp = snapshot.ApolloVirtualDisplay != null
                    ? string.Format("{0}x{1}@{2}Hz {3}%",
                        snapshot.ApolloVirtualDisplay.Width,
                        snapshot.ApolloVirtualDisplay.Height,
                        snapshot.ApolloVirtualDisplay.RefreshRateHz,
                        snapshot.ApolloVirtualDisplay.DpiPercent)
                    : (snapshot.IsApolloCloned
                        ? "Cloned"
                        : (snapshot.HasApolloCcdTarget ? "Attached" : "Inactive"));
                int physCount = (snapshot.PrimaryDisplay != null ? 1 : 0) +
                                (snapshot.OtherPhysicalDisplays != null ? snapshot.OtherPhysicalDisplays.Count : 0);
                sb.AppendLine(string.Format(
                    "Display: Topology={0}, ApolloVirtual={1}, PhysicalDisplays={2}, ApolloExtended={3}, CcdIndependent={4}",
                    snapshot.Topology,
                    vdaDisp,
                    physCount,
                    snapshot.IsApolloExtended,
                    snapshot.HasIndependentCcdSource));
            }
            else
            {
                sb.AppendLine("Display: Topology=Unknown, ApolloVirtual=Inactive, PhysicalDisplays=0, ApolloExtended=False, CcdIndependent=False");
            }

            var usb = snapshot != null ? snapshot.UsbNetwork : null;
            if (usb != null)
            {
                string linkSpeedMbps = usb.LinkSpeedBps >= 0
                    ? Math.Round(usb.LinkSpeedBps / 1000000.0, 1).ToString(System.Globalization.CultureInfo.InvariantCulture)
                    : "Unknown";
                sb.AppendLine(string.Format(
                    "USB: Found={0}, MultipleAdapters={1}, Apipa={2}, StaticIp={3}, HasGateway={4}, SubnetMismatch={5}, VpnActive={6}, WifiConnected={7}, LinkStalled={8}, LinkSpeedMbps={9}, Metric={10}",
                    usb.Found,
                    usb.MultipleAdaptersDetected,
                    usb.IsApipa,
                    usb.IsStaticIp,
                    usb.HasDefaultGateway,
                    snapshot.IsSubnetMismatch,
                    usb.IsVpnActive,
                    usb.IsWifiConnected,
                    usb.IsLinkStalled,
                    linkSpeedMbps,
                    usb.InterfaceMetric.HasValue
                        ? (usb.InterfaceMetric.Value > 0 ? usb.InterfaceMetric.Value.ToString() : "Auto")
                        : "Unknown"));
            }
            else
            {
                sb.AppendLine("USB: Found=False, MultipleAdapters=False, Apipa=False, StaticIp=False, HasGateway=False, SubnetMismatch=False, VpnActive=False, WifiConnected=False, LinkStalled=False, LinkSpeedMbps=Unknown, Metric=Unknown");
            }

            var adb = snapshot != null ? snapshot.Android : null;
            if (adb != null)
            {
                int devCount = adb.AvailableDevices != null ? adb.AvailableDevices.Count : 0;
                sb.AppendLine(string.Format(
                    "ADB: Found={0}, Connected={1}, SelectionRequired={2}, DeviceCount={3}, ArtemisInstalled={4}, ArtemisStreaming={5}",
                    adb.AdbFound,
                    adb.Connected,
                    adb.SelectionRequired,
                    devCount,
                    adb.IsArtemisInstalled,
                    adb.IsArtemisStreaming));
            }
            else
            {
                sb.AppendLine("ADB: Found=False, Connected=False, SelectionRequired=False, DeviceCount=0, ArtemisInstalled=False, ArtemisStreaming=False");
            }

            sb.AppendLine("ManifestPresent: " + manifestPresent);

            var diagTopic = TroubleshootingGuide.Resolve(snapshot, false);
            sb.AppendLine("LikelyIssue: " + diagTopic.TopicId + " - " + diagTopic.LikelyIssue);
            sb.AppendLine("RecommendedAction: " + diagTopic.RecommendedAction);

            string safeStatus = AllowListReportStatus(lastReportStatus);
            string[] allowedSteps = AllowListFailedStepNames(lastFailedSteps);
            string safeSteps = allowedSteps.Length > 0 ? string.Join(",", allowedSteps) : "None";
            sb.Append("LastInstallReport: Status=" + safeStatus + ", FailedSteps=" + safeSteps);
            return sb.ToString();
        }

        public static RecoveryStatusInfo InspectRecoveryStatus()
        {
            string programData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
            string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string machinePath = Path.Combine(programData, "TetherDisplay", "install-backup.json");
            if (!File.Exists(machinePath))
            {
                string legacy = Path.Combine(programData, "AndroidUsbDisplay", "install-backup.json");
                if (File.Exists(legacy)) machinePath = legacy;
            }
            string userPath = Path.Combine(localAppData, "TetherDisplay", "user-backup.json");
            if (!File.Exists(userPath))
            {
                string legacyUser = Path.Combine(localAppData, "AndroidUsbDisplay", "user-backup.json");
                if (File.Exists(legacyUser)) userPath = legacyUser;
            }
            return InspectRecoveryStatus(machinePath, userPath, LastReportPath);
        }

        public static RecoveryStatusInfo InspectRecoveryStatus(string machineBackupPath, string userBackupPath, string reportPath)
        {
            var info = new RecoveryStatusInfo();
            try
            {
                if (!string.IsNullOrWhiteSpace(machineBackupPath) && File.Exists(machineBackupPath))
                {
                    info.HasMachineBackup = true;
                    string raw = File.ReadAllText(machineBackupPath, Encoding.UTF8);
                    var m = Regex.Match(raw, @"""CapturedAt""\s*:\s*""([^""]+)""");
                    if (m.Success) info.BackupCapturedAt = m.Groups[1].Value;
                }
            }
            catch { }

            try
            {
                if (!string.IsNullOrWhiteSpace(userBackupPath) && File.Exists(userBackupPath))
                {
                    info.HasUserBackup = true;
                    if (string.IsNullOrEmpty(info.BackupCapturedAt))
                    {
                        string raw = File.ReadAllText(userBackupPath, Encoding.UTF8);
                        var m = Regex.Match(raw, @"""CapturedAt""\s*:\s*""([^""]+)""");
                        if (m.Success) info.BackupCapturedAt = m.Groups[1].Value;
                    }
                }
            }
            catch { }

            try
            {
                if (!string.IsNullOrWhiteSpace(reportPath) && File.Exists(reportPath))
                {
                    var serializer = new System.Web.Script.Serialization.JavaScriptSerializer();
                    var report = serializer.Deserialize<RunReport>(File.ReadAllText(reportPath, Encoding.UTF8));
                    if (report != null)
                    {
                        info.LastReportStatus = AllowListReportStatus(report.Status);
                        if (report.FailedSteps != null && report.FailedSteps.Length > 0)
                        {
                            var rawNames = new List<string>();
                            foreach (var step in report.FailedSteps)
                            {
                                if (step != null && !string.IsNullOrWhiteSpace(step.Step))
                                    rawNames.Add(step.Step);
                            }
                            info.LastFailedSteps = AllowListFailedStepNames(rawNames);
                        }
                    }
                }
            }
            catch { }

            return info;
        }

        public static string GetApolloConfigFolder()
        {
            return ApolloConfigDir;
        }

        public static string GetTetherDisplayDataFolder()
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TetherDisplay");
        }

        public static bool OpenFolderInExplorer(string folderPath)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(folderPath) || !Directory.Exists(folderPath)) return false;
                Process.Start(new ProcessStartInfo("explorer.exe", "\"" + folderPath + "\"") { UseShellExecute = true });
                return true;
            }
            catch
            {
                return false;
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
