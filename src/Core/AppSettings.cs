using System;
using System.IO;
using System.Text;
using Microsoft.Win32;

namespace TetherDisplay.Core
{
    public sealed class AppSettings
    {
        private const string RunRegKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string RunValueName = "TetherDisplay";
        private const string LegacyRunValueName = "AndroidUsbDisplay";

        public bool AutoAdbEnabled { get; set; }
        public bool WatchdogEnabled { get; set; }
        public bool StartWithWindows { get; set; }
        public string Language { get; set; }
        public string LastSyncedIp { get; set; }
        public string LastSyncedTarget { get; set; }
        public string SelectedDeviceSerial { get; set; }
        public string ExtendSide { get; set; }
        public bool FirstConnectTipDismissed { get; set; }
        public string LastError { get; private set; }

        public AppSettings()
        {
            AutoAdbEnabled = false;     // Safe Mode by default (zero ADB interaction)
            WatchdogEnabled = false;
            StartWithWindows = false;
            Language = "";              // Auto-detect OS language
            LastSyncedIp = "";
            SelectedDeviceSerial = "";
            ExtendSide = "Right";
            FirstConnectTipDismissed = false;
        }

        public static string GetSettingsFilePath()
        {
            string dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "TetherDisplay");
            return Path.Combine(dir, "settings.ini");
        }

        public static string GetLegacySettingsFilePath()
        {
            string dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "AndroidUsbDisplay");
            return Path.Combine(dir, "settings.ini");
        }

        public static AppSettings Load()
        {
            var cfg = new AppSettings();
            try
            {
                string path = GetSettingsFilePath();
                if (!File.Exists(path))
                {
                    string legacyPath = GetLegacySettingsFilePath();
                    if (File.Exists(legacyPath)) path = legacyPath;
                }
                if (File.Exists(path))
                {
                    foreach (string rawLine in File.ReadAllLines(path, Encoding.UTF8))
                    {
                        string line = (rawLine ?? "").Trim();
                        if (string.IsNullOrEmpty(line) || line.StartsWith("#")) continue;
                        int eq = line.IndexOf('=');
                        if (eq <= 0) continue;
                        string key = line.Substring(0, eq).Trim();
                        string val = line.Substring(eq + 1).Trim();

                        switch (key)
                        {
                            case "AutoAdbEnabled":
                                cfg.AutoAdbEnabled = string.Equals(val, "true", StringComparison.OrdinalIgnoreCase);
                                break;
                            case "WatchdogEnabled":
                                cfg.WatchdogEnabled = string.Equals(val, "true", StringComparison.OrdinalIgnoreCase);
                                break;
                            case "StartWithWindows":
                                cfg.StartWithWindows = string.Equals(val, "true", StringComparison.OrdinalIgnoreCase);
                                break;
                            case "Language":
                                cfg.Language = val;
                                break;
                            case "LastSyncedIp":
                                cfg.LastSyncedIp = val;
                                break;
                            case "LastSyncedTarget":
                                cfg.LastSyncedTarget = val;
                                break;
                            case "SelectedDeviceSerial":
                                cfg.SelectedDeviceSerial = val;
                                break;
                            case "ExtendSide":
                                cfg.ExtendSide = string.IsNullOrWhiteSpace(val) ? "Right" : val;
                                break;
                            case "FirstConnectTipDismissed":
                                cfg.FirstConnectTipDismissed = string.Equals(val, "true", StringComparison.OrdinalIgnoreCase);
                                break;
                        }
                    }
                }
                // Sync startup state with actual HKCU registry entry
                cfg.StartWithWindows = IsStartWithWindowsEnabled();
            }
            catch (Exception ex)
            {
                cfg.LastError = "Settings load failed: " + ex.Message;
            }
            return cfg;
        }

        public void Save()
        {
            string error;
            Save(out error);
        }

        public bool Save(out string error)
        {
            error = "";
            try
            {
                string path = GetSettingsFilePath();
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }

                var lines = new System.Collections.Generic.List<string>();
                var knownKeys = new System.Collections.Generic.Dictionary<string, string>(StringComparer.Ordinal)
                {
                    { "AutoAdbEnabled", AutoAdbEnabled ? "true" : "false" },
                    { "WatchdogEnabled", WatchdogEnabled ? "true" : "false" },
                    { "StartWithWindows", StartWithWindows ? "true" : "false" },
                    { "Language", Language ?? "" },
                    { "LastSyncedIp", LastSyncedIp ?? "" },
                    { "LastSyncedTarget", LastSyncedTarget ?? "" },
                    { "SelectedDeviceSerial", SelectedDeviceSerial ?? "" },
                    { "ExtendSide", string.IsNullOrWhiteSpace(ExtendSide) ? "Right" : ExtendSide },
                    { "FirstConnectTipDismissed", FirstConnectTipDismissed ? "true" : "false" }
                };

                string tempPath = Path.Combine(dir, Guid.NewGuid().ToString("N") + ".tmp");
                for (int attempt = 0; attempt < 3; attempt++)
                {
                    try
                    {
                        lines.Clear();
                        bool hasCurrent = File.Exists(path);
                        string readPath = hasCurrent ? path : (File.Exists(GetLegacySettingsFilePath()) ? GetLegacySettingsFilePath() : null);
                        var written = new System.Collections.Generic.HashSet<string>(StringComparer.Ordinal);
                        if (!string.IsNullOrEmpty(readPath))
                        {
                            foreach (string rawLine in File.ReadAllLines(readPath, Encoding.UTF8))
                            {
                                string trimmed = (rawLine ?? "").Trim();
                                int eq = trimmed.IndexOf('=');
                                if (eq > 0 && !trimmed.StartsWith("#"))
                                {
                                    string key = trimmed.Substring(0, eq).Trim();
                                    string val;
                                    if (knownKeys.TryGetValue(key, out val))
                                    {
                                        if (written.Add(key)) lines.Add(key + "=" + val);
                                        continue;
                                    }
                                }
                                lines.Add(rawLine ?? "");
                            }
                        }
                        if (lines.Count == 0) lines.Add("# TetherDisplay Settings (100% local)");
                        foreach (var kv in knownKeys)
                        {
                            if (written.Add(kv.Key)) lines.Add(kv.Key + "=" + kv.Value);
                        }

                        File.WriteAllLines(tempPath, lines.ToArray(), new UTF8Encoding(false));
                        if (hasCurrent)
                        {
                            File.Replace(tempPath, path, null);
                        }
                        else
                        {
                            File.Move(tempPath, path);
                        }
                        break;
                    }
                    catch (IOException)
                    {
                        if (attempt == 2) throw;
                        System.Threading.Thread.Sleep(50);
                    }
                    finally
                    {
                        if (File.Exists(tempPath))
                        {
                            try { File.Delete(tempPath); } catch { }
                        }
                    }
                }
                LastError = "";
                return true;
            }
            catch (Exception ex)
            {
                error = "Settings save failed: " + ex.Message;
                LastError = error;
                return false;
            }
        }

        public static bool IsStartWithWindowsEnabled()
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(RunRegKey, false))
                {
                    if (key == null) return false;
                    object val = key.GetValue(RunValueName);
                    if (val != null && !string.IsNullOrWhiteSpace(val.ToString())) return true;
                    object legacyVal = key.GetValue(LegacyRunValueName);
                    return legacyVal != null && !string.IsNullOrWhiteSpace(legacyVal.ToString());
                }
            }
            catch
            {
                return false;
            }
        }

        public static bool SetStartWithWindows(bool enabled, string exePath)
        {
            try
            {
                using (var key = Registry.CurrentUser.CreateSubKey(RunRegKey))
                {
                    if (key == null) return false;
                    if (key.GetValue(LegacyRunValueName) != null)
                    {
                        key.DeleteValue(LegacyRunValueName, false);
                    }
                    if (enabled)
                    {
                        key.SetValue(RunValueName, "\"" + exePath + "\" --minimized", RegistryValueKind.String);
                    }
                    else
                    {
                        if (key.GetValue(RunValueName) != null)
                        {
                            key.DeleteValue(RunValueName, false);
                        }
                    }
                }
                return true;
            }
            catch
            {
                return false;
            }
        }
    }
}
