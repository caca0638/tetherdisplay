using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Xml;

namespace TetherDisplay.Core
{
    public sealed class AdbClient
    {
        private readonly string _rootDir;

        public AdbClient(string rootDir)
        {
            _rootDir = rootDir;
        }

        public static string GetManagedDownloadsDir()
        {
            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "TetherDisplay",
                "downloads");
        }

        public string FindAdbPath()
        {
            string ignoredError;
            return FindAdbPath(out ignoredError);
        }

        public string FindAdbPath(out string adbError)
        {
            adbError = "";
            string managedAdb = Path.GetFullPath(Path.Combine(GetManagedDownloadsDir(), "platform-tools", "adb.exe"));
            string pathEnv = Environment.GetEnvironmentVariable("PATH") ?? "";
            foreach (var dir in pathEnv.Split(';'))
            {
                try
                {
                    if (string.IsNullOrWhiteSpace(dir)) continue;
                    string candidate = Path.Combine(dir.Trim(), "adb.exe");
                    if (File.Exists(candidate) &&
                        !string.Equals(Path.GetFullPath(candidate), managedAdb, StringComparison.OrdinalIgnoreCase))
                    {
                        return candidate;
                    }
                }
                catch { }
            }

            string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

            string[] candidates =
            {
                Path.Combine(localAppData, "Android", "Sdk", "platform-tools", "adb.exe"),
                @"C:\platform-tools\adb.exe",
                Path.Combine(userProfile, ".android", "platform-tools", "adb.exe")
            };

            foreach (var c in candidates)
            {
                if (File.Exists(c)) return c;
            }
            return FindVerifiedManagedAdb(_rootDir, out adbError);
        }

        public AdbExecResult RunAdbRaw(string adbPath, string args, int timeoutMs)
        {
            var res = new AdbExecResult { ExitCode = -1, StdOut = "", StdErr = "", TimedOut = false };
            if (string.IsNullOrEmpty(adbPath) || !File.Exists(adbPath))
            {
                res.StdErr = "adb.exe not found";
                return res;
            }

            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = adbPath,
                    Arguments = args,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    StandardOutputEncoding = Encoding.UTF8,
                    StandardErrorEncoding = Encoding.UTF8
                };

                using (var proc = Process.Start(psi))
                {
                    if (proc == null)
                    {
                        res.StdErr = "Failed to start adb.exe";
                        return res;
                    }
                    var outTask = proc.StandardOutput.ReadToEndAsync();
                    var errTask = proc.StandardError.ReadToEndAsync();
                    if (!proc.WaitForExit(timeoutMs))
                    {
                        res.TimedOut = true;
                        res.StdErr = "Timed out after " + timeoutMs + "ms";
                        try { proc.Kill(); } catch { }
                        return res;
                    }
                    res.ExitCode = proc.ExitCode;
                    res.StdOut = outTask.Wait(1500) ? (outTask.Result ?? "") : "";
                    res.StdErr = errTask.Wait(1500) ? (errTask.Result ?? "") : "";
                    return res;
                }
            }
            catch (Exception ex)
            {
                res.StdErr = ex.Message;
                return res;
            }
        }

        public AdbExecResult RunForDevice(string adbPath, string serial, string deviceArgs, int timeoutMs)
        {
            if (string.IsNullOrWhiteSpace(serial))
            {
                return new AdbExecResult { ExitCode = -1, StdErr = "Target ADB serial is required." };
            }
            return RunAdbRaw(adbPath, "-s \"" + serial.Replace("\"", "") + "\" " + deviceArgs, timeoutMs);
        }

        public static List<AdbDeviceEntry> ParseDevicesOutput(string rawOutput)
        {
            var list = new List<AdbDeviceEntry>();
            if (string.IsNullOrWhiteSpace(rawOutput)) return list;

            using (var sr = new StringReader(rawOutput))
            {
                string line;
                while ((line = sr.ReadLine()) != null)
                {
                    string trimmed = line.Trim();
                    if (string.IsNullOrEmpty(trimmed) ||
                        trimmed.StartsWith("List of devices", StringComparison.OrdinalIgnoreCase) ||
                        trimmed.StartsWith("*", StringComparison.Ordinal))
                    {
                        continue;
                    }

                    var m = Regex.Match(trimmed, @"^([^\s]+)\s+(device|unauthorized|offline|recovery|sideload)\b(.*)$");
                    if (!m.Success) continue;

                    string serial = m.Groups[1].Value;
                    string state = m.Groups[2].Value;
                    string rest = m.Groups[3].Value;

                    string model = "";
                    var mModel = Regex.Match(rest, @"model:([^\s]+)");
                    if (mModel.Success) model = mModel.Groups[1].Value.Replace('_', ' ');

                    list.Add(new AdbDeviceEntry
                    {
                        Serial = serial,
                        State = state,
                        Model = model
                    });
                }
            }
            return list;
        }

        public static AdbDeviceEntry ResolveTargetDevice(List<AdbDeviceEntry> devices, string pinnedSerial, out bool selectionRequired, out string reason)
        {
            selectionRequired = false;
            reason = "";
            if (devices == null || devices.Count == 0) return null;

            var ready = devices.Where(d => string.Equals(d.State, "device", StringComparison.OrdinalIgnoreCase)).ToList();

            if (!string.IsNullOrWhiteSpace(pinnedSerial))
            {
                var pinned = devices.FirstOrDefault(d => string.Equals(d.Serial, pinnedSerial, StringComparison.Ordinal));
                if (pinned != null)
                {
                    if (string.Equals(pinned.State, "device", StringComparison.OrdinalIgnoreCase))
                        return pinned;
                    reason = "Pinned device " + pinned.Serial + " is " + pinned.State;
                    return null;
                }

                selectionRequired = devices.Count > 0;
                reason = devices.Count > 0
                    ? "Pinned device " + pinnedSerial + " is not connected (" + devices.Count + " other device(s) detected — select target device)."
                    : "Pinned device " + pinnedSerial + " is not connected.";
                return null;
            }

            if (ready.Count == 1 && devices.Count == 1)
            {
                return ready[0];
            }

            if (devices.Count > 1)
            {
                selectionRequired = true;
                reason = "Multiple ADB devices connected (" + devices.Count + ") — explicit serial selection required.";
                return null;
            }

            if (devices.Count == 1 && ready.Count == 0)
            {
                reason = "Device " + devices[0].Serial + " is " + devices[0].State + " (check USB Debugging authorization).";
                return null;
            }

            return null;
        }

        public AndroidDeviceStatus InspectDevice(bool allowAdb, string pinnedSerial)
        {
            var st = new AndroidDeviceStatus();
            string adbError;
            string adb = FindAdbPath(out adbError);
            st.AdbPath = adb;
            st.AdbFound = !string.IsNullOrEmpty(adb);
            if (!st.AdbFound && !string.IsNullOrEmpty(adbError))
            {
                st.LastAdbError = adbError;
            }
            if (!allowAdb || !st.AdbFound) return st;

            var devExec = RunAdbRaw(adb, "devices -l", 8000);
            if (!devExec.Success)
            {
                st.LastAdbError = devExec.ErrorSummary;
                return st;
            }

            st.AvailableDevices = ParseDevicesOutput(devExec.StdOut);
            bool selectionReq;
            string reason;
            var target = ResolveTargetDevice(st.AvailableDevices, pinnedSerial, out selectionReq, out reason);
            st.SelectionRequired = selectionReq;
            if (!string.IsNullOrEmpty(reason)) st.LastAdbError = reason;
            if (target == null) return st;

            st.Connected = true;
            st.Serial = target.Serial;

            string cmd = "shell \"echo MFR=$(getprop ro.product.manufacturer); " +
                         "echo MDL=$(getprop ro.product.model); " +
                         "echo VER=$(getprop ro.build.version.release); " +
                         "echo SDK=$(getprop ro.build.version.sdk); " +
                         "echo SIZ=$(wm size 2>/dev/null | head -n 1); " +
                         "echo BRI=$(settings get system screen_brightness 2>/dev/null); " +
                         "echo ART=$(pm path com.limelight.noir 2>/dev/null); " +
                         "echo FOC=$(dumpsys window 2>/dev/null | grep mCurrentFocus | head -n 1); " +
                         "echo BAT=$(dumpsys battery 2>/dev/null | grep -E 'level:|temperature:' | head -n 2 | tr '\\n' ' '); " +
                         "echo UIP=$({ ip -4 addr show usb0 2>/dev/null; ip -4 addr show rndis0 2>/dev/null; ip -4 addr show ncm0 2>/dev/null; } | tr '\\n' ' ')\"";

            var tele = RunForDevice(adb, target.Serial, cmd, 6000);
            if (!tele.Success)
            {
                st.LastAdbError = tele.ErrorSummary;
                return st;
            }

            string raw = tele.StdOut;
            st.Manufacturer = ExtractLine(raw, "MFR=");
            st.Model = ExtractLine(raw, "MDL=");
            st.AndroidVersion = ExtractLine(raw, "VER=");
            st.ApiLevel = ExtractLine(raw, "SDK=");

            string siz = ExtractLine(raw, "SIZ=");
            var mSize = Regex.Match(siz, @"(\d+x\d+)");
            st.ScreenSize = mSize.Success ? mSize.Groups[1].Value : siz;

            string bri = ExtractLine(raw, "BRI=");
            int briNum;
            if (int.TryParse(bri, out briNum))
            {
                st.BrightnessPercent = Math.Max(0, Math.Min(100, (int)Math.Round(briNum / 255.0 * 100.0)));
            }

            string art = ExtractLine(raw, "ART=");
            st.IsArtemisInstalled = !string.IsNullOrEmpty(art) && art.IndexOf("package:", StringComparison.OrdinalIgnoreCase) >= 0;

            string foc = ExtractLine(raw, "FOC=");
            st.IsArtemisStreaming = foc.IndexOf("com.limelight.Game", StringComparison.OrdinalIgnoreCase) >= 0;

            string bat = ExtractLine(raw, "BAT=");
            var mLvl = Regex.Match(bat, @"level:\s*(\d+)");
            if (mLvl.Success) int.TryParse(mLvl.Groups[1].Value, out briNum); else briNum = 0;
            st.BatteryLevel = briNum;

            var mTmp = Regex.Match(bat, @"temperature:\s*(\d+)");
            int tmpRaw;
            if (mTmp.Success && int.TryParse(mTmp.Groups[1].Value, out tmpRaw))
            {
                st.BatteryTempC = tmpRaw / 10.0;
            }

            string uip = ExtractLine(raw, "UIP=");
            var mIp = Regex.Match(uip, @"\binet\s+(\d+\.\d+\.\d+\.\d+)/(\d+)");
            if (mIp.Success)
            {
                st.PhoneUsbIp = mIp.Groups[1].Value;
                int prefix;
                if (int.TryParse(mIp.Groups[2].Value, out prefix) && prefix >= 0 && prefix <= 32)
                    st.PhoneUsbPrefixLength = prefix;
            }

            return st;
        }

        public ActionResult SetAmoledSafeBrightness(string serial, int percent)
        {
            string adb = FindAdbPath();
            if (string.IsNullOrEmpty(adb))
                return new ActionResult { Success = false, Message = "ADB not found." };
            if (string.IsNullOrWhiteSpace(serial))
                return new ActionResult { Success = false, Message = "No target Android device selected." };

            int val = Math.Max(15, Math.Min(255, (int)Math.Round(percent / 100.0 * 255.0)));
            var r1 = RunForDevice(adb, serial, "shell settings put system screen_brightness_mode 0", 4000);
            if (!r1.Success) return new ActionResult { Success = false, Message = r1.ErrorSummary };
            var r2 = RunForDevice(adb, serial, "shell settings put system screen_brightness " + val, 4000);
            if (!r2.Success) return new ActionResult { Success = false, Message = r2.ErrorSummary };

            return new ActionResult
            {
                Success = true,
                Message = string.Format("Brightness -> {0}% ({1})", percent, serial)
            };
        }

        public ActionResult InstantDisconnect(string serial)
        {
            string adb = FindAdbPath();
            if (string.IsNullOrEmpty(adb))
                return new ActionResult { Success = false, Message = "ADB not found." };
            if (string.IsNullOrWhiteSpace(serial))
                return new ActionResult { Success = false, Message = "No target Android device selected." };

            // Send HOME instead of force-stop to avoid abrupt UDP teardown crashes on Apollo 0.4.6.
            // Note: Android Home can place Artemis into PiP rather than stopping the stream; MainWindow verifies display removal.
            var homeRes = RunForDevice(adb, serial, "shell input keyevent 3", 5000);
            if (!homeRes.Success)
                return new ActionResult { Success = false, Message = "Disconnect failed: " + homeRes.ErrorSummary };

            return new ActionResult
            {
                Success = true,
                Message = "Sent Home on " + serial + " — verifying whether the virtual display closes (if still active, tap Quit App in Artemis)."
            };
        }

        public ActionResult HealUsbTethering(string serial)
        {
            string adb = FindAdbPath();
            if (string.IsNullOrEmpty(adb) || string.IsNullOrWhiteSpace(serial))
                return new ActionResult { Success = false, Message = "ADB or target device missing." };

            var launch = RunForDevice(adb, serial, "shell am start -a android.settings.TETHER_SETTINGS", 5000);
            if (!launch.Success) return new ActionResult { Success = false, Message = launch.ErrorSummary };
            Thread.Sleep(1100);

            var doc = DumpUi(adb, serial, "aud_teth.xml");
            if (doc != null)
            {
                XmlNode usbNode = null;
                var allNodes = doc.SelectNodes("//node");
                if (allNodes != null)
                {
                    foreach (XmlNode n in allNodes)
                    {
                        string t = GetAttr(n, "text");
                        string d = GetAttr(n, "content-desc");
                        if (t.IndexOf("USB", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            d.IndexOf("USB", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            usbNode = n;
                            break;
                        }
                    }
                }
                int[] uBounds = usbNode != null ? ParseBounds(GetAttr(usbNode, "bounds")) : null;
                if (uBounds != null)
                {
                    int uMidY = (uBounds[1] + uBounds[3]) / 2;
                    var switches = doc.SelectNodes("//node[@checkable='true']");
                    XmlNode best = null;
                    int bestDist = 99999;
                    if (switches != null)
                    {
                        foreach (XmlNode sw in switches)
                        {
                            int[] sb = ParseBounds(GetAttr(sw, "bounds"));
                            if (sb == null) continue;
                            int dist = Math.Abs(((sb[1] + sb[3]) / 2) - uMidY);
                            if (dist < bestDist && dist < 180)
                            {
                                bestDist = dist;
                                best = sw;
                            }
                        }
                    }

                    if (best != null)
                    {
                        int[] sc = GetCenter(GetAttr(best, "bounds"));
                        bool isChecked = GetAttr(best, "checked") == "true";
                        if (isChecked)
                        {
                            var tapOff = RunForDevice(adb, serial, string.Format("shell input tap {0} {1}", sc[0], sc[1]), 4000);
                            if (!tapOff.Success)
                                return new ActionResult { Success = false, Message = "USB Tethering tap failed: " + tapOff.ErrorSummary };
                            Thread.Sleep(2500);
                            var tapOn = RunForDevice(adb, serial, string.Format("shell input tap {0} {1}", sc[0], sc[1]), 4000);
                            if (!tapOn.Success)
                                return new ActionResult { Success = false, Message = "USB Tethering tap failed: " + tapOn.ErrorSummary };
                            Thread.Sleep(3500);
                        }
                        else
                        {
                            var tapOn = RunForDevice(adb, serial, string.Format("shell input tap {0} {1}", sc[0], sc[1]), 4000);
                            if (!tapOn.Success)
                                return new ActionResult { Success = false, Message = "USB Tethering tap failed: " + tapOn.ErrorSummary };
                            Thread.Sleep(3500);
                        }
                        return new ActionResult { Success = true, Message = "USB Tethering refreshed on " + serial };
                    }
                }
            }
            return new ActionResult { Success = false, Message = "Could not locate USB Tethering switch automatically." };
        }

        public static int[] FindHostCardTapPoint(XmlDocument pcViewDoc, string expectedHostName, out bool isAmbiguous, out List<string> foundHosts)
        {
            foundHosts = new List<string>();
            isAmbiguous = false;
            if (pcViewDoc == null) return null;

            var labels = pcViewDoc.SelectNodes("//node[@resource-id='com.limelight.noir:id/grid_text']");
            var matches = new List<XmlNode>();
            string expected = (expectedHostName ?? "").Trim();
            foreach (XmlNode label in labels)
            {
                string host = GetAttr(label, "text").Trim();
                if (host.Length == 0) continue;
                foundHosts.Add(host);
                if (string.Equals(host, expected, StringComparison.OrdinalIgnoreCase)) matches.Add(label);
            }
            var point = matches.Count == 1 ? GetCenter(GetAttr(matches[0], "bounds")) : null;
            isAmbiguous = point == null &&
                (labels.Count > 0 || pcViewDoc.SelectNodes("//node[@resource-id='com.limelight.noir:id/grid_image']").Count > 0);
            return point;
        }

        public static int[] FindAppProfileTapPoint(XmlDocument appViewDoc, string expectedProfileName, out bool isAmbiguous)
        {
            isAmbiguous = false;
            if (appViewDoc == null) return null;

            string expected = (expectedProfileName ?? "").Trim();
            var matches = new List<XmlNode>();
            if (expected.Length > 0)
            {
                foreach (XmlNode node in appViewDoc.SelectNodes("//node[@text or @content-desc]"))
                {
                    if (string.Equals(GetAttr(node, "text").Trim(), expected, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(GetAttr(node, "content-desc").Trim(), expected, StringComparison.OrdinalIgnoreCase))
                        matches.Add(node);
                }
            }
            var point = matches.Count == 1 ? GetCenter(GetAttr(matches[0], "bounds")) : null;
            isAmbiguous = point == null &&
                (matches.Count > 0 || appViewDoc.SelectNodes("//node[@resource-id='com.limelight.noir:id/grid_image']").Count > 0);
            return point;
        }

        public static bool IsHostOfflineDialog(XmlDocument doc)
        {
            if (doc == null) return false;
            if (doc.SelectSingleNode("//node[@resource-id='com.limelight.noir:id/grid_image']") != null)
                return false;

            var msgNode = doc.SelectSingleNode("//node[@resource-id='android:id/message']");
            if (msgNode != null && Regex.IsMatch(GetAttr(msgNode, "text"), @"\b\d{4}\b"))
                return false;

            return doc.SelectSingleNode("//node[@resource-id='android:id/alertTitle']") != null ||
                   doc.SelectSingleNode("//node[@resource-id='android:id/select_dialog_listview']") != null ||
                   doc.SelectSingleNode("//node[@resource-id='android:id/list']") != null;
        }

        public ActionResult ConnectStream(
            string serial,
            string usbIp,
            string expectedHostName,
            string expectedProfileName,
            bool skipIpEntry,
            Action<string> logCallback)
        {
            string adb = FindAdbPath();
            if (string.IsNullOrEmpty(adb))
                return new ActionResult { Success = false, Message = "ADB not found. Add IP manually in Artemis: " + usbIp };
            if (string.IsNullOrWhiteSpace(serial))
                return new ActionResult { Success = false, Message = "Target Android device serial is not selected." };

            // Check / auto-install Artemis APK
            var pmRes = RunForDevice(adb, serial, "shell pm path com.limelight.noir", 5000);
            if (!pmRes.Success && pmRes.TimedOut)
                return new ActionResult { Success = false, Message = pmRes.ErrorSummary };

            if (string.IsNullOrEmpty(pmRes.StdOut) || pmRes.StdOut.IndexOf("package:", StringComparison.OrdinalIgnoreCase) < 0)
            {
                string apkVerifyError = "";
                string apk = FindVerifiedArtemisApk(_rootDir, out apkVerifyError);
                if (!string.IsNullOrEmpty(apk))
                {
                    if (logCallback != null) logCallback("Installing verified Artemis APK -> " + serial);
                    var inst = RunForDevice(adb, serial, "install -r \"" + apk + "\"", 35000);
                    if (!inst.Success || inst.StdOut.IndexOf("Success", StringComparison.OrdinalIgnoreCase) < 0)
                    {
                        return new ActionResult
                        {
                            Success = false,
                            Message = "ADB install failed (" + inst.ErrorSummary + "). Install manually: " + apk
                        };
                    }
                    skipIpEntry = false;
                }
                else if (!string.IsNullOrEmpty(apkVerifyError))
                {
                    return new ActionResult { Success = false, Message = apkVerifyError };
                }
                else
                {
                    return new ActionResult { Success = false, Message = "Artemis not installed on " + serial + ". Run Install & Repair first." };
                }
            }

            // Fast path when the same device, address, host and profile were verified earlier.
            if (skipIpEntry)
            {
                if (logCallback != null) logCallback("Fast Connect (" + usbIp + " -> " + expectedHostName + ")...");
                var openPc = RunForDevice(adb, serial, "shell am start -f 0x14000000 -n com.limelight.noir/com.limelight.PcView", 5000);
                if (!openPc.Success) return new ActionResult { Success = false, Message = openPc.ErrorSummary };
                Thread.Sleep(1500);

                var dFastPc = DumpUi(adb, serial, "aud_fpc.xml");
                bool hostAmbig;
                List<string> hosts;
                int[] hostPt = FindHostCardTapPoint(dFastPc, expectedHostName, out hostAmbig, out hosts);
                if (hostAmbig)
                {
                    return new ActionResult
                    {
                        Success = false,
                        NeedsManualSelection = true,
                        Message = string.Format("Artemis'te birden çok host var ({0}). Lütfen telefonda '{1}' -> '{2}' seçin.", string.Join(", ", hosts), expectedHostName, expectedProfileName)
                    };
                }
                if (hostPt != null)
                {
                    RunForDevice(adb, serial, string.Format("shell input tap {0} {1}", hostPt[0], hostPt[1]), 4000);
                    Thread.Sleep(1700);
                    var dFastApp = DumpUi(adb, serial, "aud_fapp.xml");
                    bool isOfflineMenu = IsHostOfflineDialog(dFastApp);
                    if (!isOfflineMenu && dFastApp != null)
                    {
                        var fastRes = HandleAppViewOrPin(adb, serial, dFastApp, usbIp, expectedHostName, expectedProfileName, logCallback);
                        if (fastRes != null) return fastRes;
                    }
                }
                if (logCallback != null) logCallback("Host offline/changed — syncing IP (" + usbIp + ")...");
            }

            // Full IP sync path via AddComputerManually (FLAG_ACTIVITY_NEW_TASK | FLAG_ACTIVITY_CLEAR_TOP avoids force-stop)
            var addIntent = RunForDevice(adb, serial, "shell am start -f 0x14000000 -n com.limelight.noir/com.limelight.preferences.AddComputerManually", 5000);
            if (!addIntent.Success) return new ActionResult { Success = false, Message = addIntent.ErrorSummary };
            Thread.Sleep(900);

            var dAdd = DumpUi(adb, serial, "aud_add.xml");
            if (dAdd != null)
            {
                var edit = dAdd.SelectSingleNode("//node[@resource-id='com.limelight.noir:id/hostTextView']");
                var ok = dAdd.SelectSingleNode("//node[@resource-id='com.limelight.noir:id/addPcButton']");
                if (edit != null)
                {
                    int[] ec = GetCenter(GetAttr(edit, "bounds"));
                    if (ec != null)
                    {
                        RunForDevice(adb, serial, string.Format("shell input tap {0} {1}", ec[0], ec[1]), 4000);
                        Thread.Sleep(250);
                        RunForDevice(adb, serial, "shell input text " + usbIp, 4000);
                        Thread.Sleep(250);
                        RunForDevice(adb, serial, "shell input keyevent 111", 4000);
                        Thread.Sleep(250);
                    }
                }
                if (ok != null)
                {
                    int[] oc = GetCenter(GetAttr(ok, "bounds"));
                    if (oc != null)
                    {
                        RunForDevice(adb, serial, string.Format("shell input tap {0} {1}", oc[0], oc[1]), 4000);
                        Thread.Sleep(2500);
                    }
                    else
                    {
                        RunForDevice(adb, serial, "shell input keyevent 66", 4000);
                        Thread.Sleep(2500);
                    }
                }
                else
                {
                    // Fallback for landscape/IME layouts where addPcButton is obscured or absent
                    RunForDevice(adb, serial, "shell input keyevent 66", 4000);
                    Thread.Sleep(2500);
                }
            }

            // Match exact host card on PcView
            var dPc = DumpUi(adb, serial, "aud_pc.xml");
            bool ambig;
            List<string> foundHosts;
            int[] pcPt = FindHostCardTapPoint(dPc, expectedHostName, out ambig, out foundHosts);
            if (pcPt == null && !ambig)
            {
                RunForDevice(adb, serial, "shell am start -n com.limelight.noir/com.limelight.PcView", 5000);
                Thread.Sleep(1500);
                dPc = DumpUi(adb, serial, "aud_pc2.xml");
                pcPt = FindHostCardTapPoint(dPc, expectedHostName, out ambig, out foundHosts);
            }

            if (ambig)
            {
                return new ActionResult
                {
                    Success = false,
                    NeedsManualSelection = true,
                    Message = string.Format("Artemis'te birden çok host bulundu ({0}). Lütfen '{1}' -> '{2}' seçin.", string.Join(", ", foundHosts), expectedHostName, expectedProfileName)
                };
            }

            if (pcPt == null)
            {
                return new ActionResult
                {
                    Success = false,
                    NeedsManualSelection = true,
                    Message = string.Format("Artemis'te '{0}' kartı bulunamadı. Lütfen telefonda '{0}' -> '{1}' seçin.", expectedHostName, expectedProfileName)
                };
            }

            RunForDevice(adb, serial, string.Format("shell input tap {0} {1}", pcPt[0], pcPt[1]), 4000);
            Thread.Sleep(1700);

            var dApp = DumpUi(adb, serial, "aud_app.xml");
            var finalRes = HandleAppViewOrPin(adb, serial, dApp, usbIp, expectedHostName, expectedProfileName, logCallback);
            if (finalRes != null) return finalRes;

            return new ActionResult
            {
                Success = false,
                NeedsManualSelection = true,
                Message = string.Format("Artemis'te '{0}' profili otomatik seçilemedi — lütfen telefonda '{0}' kartına dokunun.", expectedProfileName)
            };
        }

        private ActionResult HandleAppViewOrPin(
            string adb,
            string serial,
            XmlDocument dApp,
            string usbIp,
            string expectedHostName,
            string expectedProfileName,
            Action<string> logCallback)
        {
            if (dApp == null) return null;

            // Check pairing PIN dialog first
            var msgNode = dApp.SelectSingleNode("//node[@resource-id='android:id/message']");
            if (msgNode != null)
            {
                string txt = GetAttr(msgNode, "text");
                var mPin = Regex.Match(txt, @"\b(\d{4})\b");
                if (mPin.Success)
                {
                    return new ActionResult
                    {
                        Success = true,
                        PairingPin = mPin.Groups[1].Value,
                        Message = "PIN (" + expectedHostName + "): " + mPin.Groups[1].Value
                    };
                }
            }

            if (IsHostOfflineDialog(dApp))
            {
                return new ActionResult
                {
                    Success = false,
                    NeedsManualSelection = false,
                    Message = Strings.CurrentLang == "tr"
                        ? string.Format("Artemis '{0}' bilgisayarına ulaşamıyor (Çevrimdışı/Yenileniyor menüsü). USB hattını kontrol edip tekrar deneyin.", expectedHostName)
                        : string.Format("Artemis cannot reach '{0}' (offline/refreshing menu). Check or reset the USB link and try again.", expectedHostName)
                };
            }

            bool appAmbig;
            int[] appPt = FindAppProfileTapPoint(dApp, expectedProfileName, out appAmbig);
            if (appAmbig)
            {
                return new ActionResult
                {
                    Success = false,
                    NeedsManualSelection = true,
                    Message = string.Format("Artemis'te birden çok profil var ve etiketler okunamadı — lütfen telefonda '{0}' kartına dokunun.", expectedProfileName)
                };
            }

            if (appPt != null)
            {
                if (logCallback != null) logCallback("Launching '" + expectedProfileName + "'...");
                var tapRes = RunForDevice(adb, serial, string.Format("shell input tap {0} {1}", appPt[0], appPt[1]), 4000);
                if (!tapRes.Success) return new ActionResult { Success = false, Message = tapRes.ErrorSummary };
                Thread.Sleep(3000);
                return new ActionResult { Success = true, Message = "Launch requested for '" + expectedProfileName + "' (" + usbIp + ")" };
            }

            return null;
        }

        private XmlDocument DumpUi(string adb, string serial, string fileName)
        {
            var d = RunForDevice(adb, serial, "shell uiautomator dump /sdcard/" + fileName, 6000);
            if (!d.Success) return null;
            var c = RunForDevice(adb, serial, "shell cat /sdcard/" + fileName, 5000);
            if (!c.Success || string.IsNullOrWhiteSpace(c.StdOut)) return null;
            string xml = c.StdOut;
            int idx = xml.IndexOf("<?xml", StringComparison.Ordinal);
            if (idx > 0) xml = xml.Substring(idx);
            try
            {
                var doc = new XmlDocument();
                doc.LoadXml(xml);
                return doc;
            }
            catch
            {
                return null;
            }
        }

        private static string ExtractLine(string raw, string prefix)
        {
            using (var sr = new StringReader(raw))
            {
                string line;
                while ((line = sr.ReadLine()) != null)
                {
                    if (line.StartsWith(prefix, StringComparison.Ordinal))
                        return line.Substring(prefix.Length).Trim();
                }
            }
            return "";
        }

        private static string GetAttr(XmlNode node, string name)
        {
            if (node == null || node.Attributes == null || node.Attributes[name] == null) return "";
            return node.Attributes[name].Value ?? "";
        }

        private static int[] ParseBounds(string bounds)
        {
            var m = Regex.Match(bounds ?? "", @"\[(\d+),(\d+)\]\[(\d+),(\d+)\]");
            if (!m.Success) return null;
            return new[]
            {
                int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture),
                int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture),
                int.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture),
                int.Parse(m.Groups[4].Value, CultureInfo.InvariantCulture)
            };
        }

        private static int[] GetCenter(string bounds)
        {
            int[] b = ParseBounds(bounds);
            if (b == null) return null;
            return new[] { (b[0] + b[2]) / 2, (b[1] + b[3]) / 2 };
        }

        private sealed class DependencyPin
        {
            public string File { get; set; }
            public string Sha256 { get; set; }
        }

        private static DependencyPin ReadDependencyPin(string rootDir, string name, out string error)
        {
            error = "";
            string manifestPath = Path.Combine(rootDir, "dependency-hashes.json");
            if (!File.Exists(manifestPath)) return null;

            try
            {
                string raw = File.ReadAllText(manifestPath, Encoding.UTF8);
                var serializer = new JavaScriptSerializer();
                var root = serializer.DeserializeObject(raw) as Dictionary<string, object>;
                if (root == null)
                {
                    error = "Invalid dependency-hashes.json format.";
                    return null;
                }

                object entryObj;
                if (!root.TryGetValue(name, out entryObj)) return null;

                var entry = entryObj as Dictionary<string, object>;
                if (entry == null)
                {
                    error = "Invalid dependency pin for " + name + " in dependency-hashes.json.";
                    return null;
                }

                object fileObj, shaObj;
                string file = entry.TryGetValue("File", out fileObj) && fileObj != null ? fileObj.ToString() : "";
                string sha = entry.TryGetValue("Sha256", out shaObj) && shaObj != null ? shaObj.ToString() : "";

                string pattern = null;
                if (string.Equals(name, "Apollo", StringComparison.Ordinal))
                    pattern = @"^Apollo-[a-z0-9_.-]+\.exe$";
                else if (string.Equals(name, "Artemis", StringComparison.Ordinal))
                    pattern = @"^artemis-[a-z0-9_.-]+\.apk$";
                else if (string.Equals(name, "PlatformTools", StringComparison.Ordinal))
                    pattern = @"^platform-tools-[a-z0-9_.-]+\.zip$";

                if (string.IsNullOrEmpty(pattern) ||
                    !Regex.IsMatch(file, pattern, RegexOptions.IgnoreCase) ||
                    !Regex.IsMatch(sha, @"\A[0-9a-fA-F]{64}\z"))
                {
                    error = "Invalid dependency pin for " + name + " in dependency-hashes.json.";
                    return null;
                }

                return new DependencyPin { File = file, Sha256 = sha.ToLowerInvariant() };
            }
            catch (Exception ex)
            {
                error = "Failed to read dependency-hashes.json: " + ex.Message;
                return null;
            }
        }

        public static string ComputeStreamSha256(Stream stream)
        {
            using (var sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(stream);
                var sb = new StringBuilder(hash.Length * 2);
                for (int i = 0; i < hash.Length; i++)
                {
                    sb.Append(hash[i].ToString("x2", CultureInfo.InvariantCulture));
                }
                return sb.ToString();
            }
        }

        public static string ComputeFileSha256(string filePath)
        {
            using (var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                return ComputeStreamSha256(fs);
            }
        }

        public static string FindVerifiedArtemisApk(string rootDir, out string verificationError)
        {
            return FindVerifiedArtemisApk(rootDir, GetManagedDownloadsDir(), out verificationError);
        }

        public static string FindVerifiedArtemisApk(string rootDir, string downloadsDir, out string verificationError)
        {
            verificationError = "";
            if (string.IsNullOrWhiteSpace(rootDir)) return null;

            string dlDir = string.IsNullOrWhiteSpace(downloadsDir) ? GetManagedDownloadsDir() : downloadsDir;
            string pinError;
            var pin = ReadDependencyPin(rootDir, "Artemis", out pinError);
            if (!string.IsNullOrEmpty(pinError))
            {
                verificationError = pinError;
                return null;
            }

            if (pin == null)
            {
                try
                {
                    if (Directory.Exists(dlDir) && Directory.GetFiles(dlDir, "artemis-*.apk").Length > 0)
                    {
                        verificationError = "Cached Artemis APK cannot be installed without a matching pin in dependency-hashes.json. Configure dependency-hashes.json or install Artemis manually.";
                    }
                }
                catch { }
                return null;
            }

            string apkPath = Path.Combine(dlDir, pin.File);
            if (!File.Exists(apkPath))
            {
                verificationError = "Pinned Artemis APK not found in " + dlDir + ": " + pin.File;
                return null;
            }

            try
            {
                string actual = ComputeFileSha256(apkPath);
                if (!string.Equals(actual, pin.Sha256, StringComparison.OrdinalIgnoreCase))
                {
                    verificationError = "SHA-256 mismatch for " + pin.File + ". Replace the cached file with a trusted copy.";
                    return null;
                }
                return apkPath;
            }
            catch (Exception ex)
            {
                verificationError = "Could not verify Artemis APK " + pin.File + ": " + ex.Message;
                return null;
            }
        }

        public static string FindVerifiedManagedAdb(string rootDir, out string verificationError)
        {
            return FindVerifiedManagedAdb(rootDir, GetManagedDownloadsDir(), out verificationError);
        }

        public static string FindVerifiedManagedAdb(string rootDir, string downloadsDir, out string verificationError)
        {
            verificationError = "";
            if (string.IsNullOrWhiteSpace(rootDir)) return null;

            string pinError;
            var pin = ReadDependencyPin(rootDir, "PlatformTools", out pinError);
            if (!string.IsNullOrEmpty(pinError))
            {
                verificationError = pinError;
                return null;
            }
            if (pin == null) return null;

            string dlDir = string.IsNullOrWhiteSpace(downloadsDir) ? GetManagedDownloadsDir() : downloadsDir;
            string zipPath = Path.Combine(dlDir, pin.File);
            if (!File.Exists(zipPath)) return null;

            try
            {
                string actualZip = ComputeFileSha256(zipPath);
                if (!string.Equals(actualZip, pin.Sha256, StringComparison.OrdinalIgnoreCase))
                {
                    verificationError = "SHA-256 mismatch for " + pin.File + ". Replace the cached file with a trusted copy.";
                    return null;
                }

                string adbDir = Path.Combine(dlDir, "platform-tools");
                string[] requiredFiles = { "AdbWinApi.dll", "AdbWinUsbApi.dll", "adb.exe" };
                using (var zip = ZipFile.OpenRead(zipPath))
                {
                    foreach (string file in requiredFiles)
                    {
                        string expectedEntryName = "platform-tools/" + file;
                        var entries = zip.Entries.Where(candidate => string.Equals(
                            candidate.FullName.Replace('\\', '/'), expectedEntryName, StringComparison.OrdinalIgnoreCase)).ToList();
                        if (entries.Count != 1)
                        {
                            verificationError = "Expected one " + file + " in the verified Platform-Tools archive.";
                            return null;
                        }
                        var entry = entries[0];

                        string extractedPath = Path.Combine(adbDir, file);
                        if (!File.Exists(extractedPath))
                        {
                            verificationError = "Missing or modified Platform-Tools file: " + extractedPath;
                            return null;
                        }

                        string expected;
                        using (var entryStream = entry.Open())
                        {
                            expected = ComputeStreamSha256(entryStream);
                        }

                        string actual = ComputeFileSha256(extractedPath);
                        if (!string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase))
                        {
                            verificationError = "Missing or modified Platform-Tools file: " + extractedPath;
                            return null;
                        }
                    }
                }
                return Path.Combine(adbDir, "adb.exe");
            }
            catch (Exception ex)
            {
                verificationError = "Could not verify Platform-Tools archive " + pin.File + ": " + ex.Message;
                return null;
            }
        }
    }
}
