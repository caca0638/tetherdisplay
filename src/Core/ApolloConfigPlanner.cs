using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace TetherDisplay.Core
{
    public enum ConfigChangeAction
    {
        Unchanged = 0,
        Add = 1,
        Update = 2,
        Preserve = 3
    }

    public sealed class ApolloManagedOptions
    {
        public string Encoder { get; set; }
        public int MaxBitrateKbps { get; set; }
        public bool LanEncryptionEnabled { get; set; }

        public ApolloManagedOptions()
        {
            Encoder = "auto";
            MaxBitrateKbps = 0;
            LanEncryptionEnabled = false;
        }
    }

    public sealed class ConfigChangeEntry
    {
        public string Key { get; set; }
        public string CurrentValue { get; set; }
        public string ProposedValue { get; set; }
        public ConfigChangeAction Action { get; set; }
    }

    public sealed class ApolloConfigPreview
    {
        public List<ConfigChangeEntry> Changes { get; set; }
        public List<string> PreservedCustomKeys { get; set; }
        public string AppsSummary { get; set; }
        public string SystemSummary { get; set; }

        public bool HasPendingChanges
        {
            get
            {
                return Changes != null && Changes.Any(c => c.Action == ConfigChangeAction.Add || c.Action == ConfigChangeAction.Update);
            }
        }

        public ApolloConfigPreview()
        {
            Changes = new List<ConfigChangeEntry>();
            PreservedCustomKeys = new List<string>();
            AppsSummary = "";
            SystemSummary = "";
        }

        public string FormatReport()
        {
            var sb = new StringBuilder();
            sb.AppendLine(Strings.T("rep_sec_changes"));
            var pending = Changes.Where(c => c.Action == ConfigChangeAction.Add || c.Action == ConfigChangeAction.Update).ToList();
            if (pending.Count == 0)
            {
                sb.AppendLine("  " + Strings.T("rep_none_changes"));
            }
            else
            {
                foreach (var c in pending)
                {
                    if (c.Action == ConfigChangeAction.Add)
                        sb.AppendLine(string.Format("  [+] {0} = {1}  ({2})", c.Key, c.ProposedValue, Strings.T("rep_act_add")));
                    else
                        sb.AppendLine(string.Format("  [~] {0}: {1} -> {2}  ({3})", c.Key, c.CurrentValue, c.ProposedValue, Strings.T("rep_act_update")));
                }
            }

            var unchanged = Changes.Where(c => c.Action == ConfigChangeAction.Unchanged || c.Action == ConfigChangeAction.Preserve).ToList();
            if (unchanged.Count > 0)
            {
                sb.AppendLine();
                foreach (var c in unchanged)
                {
                    sb.AppendLine(string.Format("  [=] {0} = {1}  ({2})", c.Key, c.ProposedValue, Strings.T("rep_act_unchanged")));
                }
            }

            sb.AppendLine();
            sb.AppendLine(Strings.T("rep_sec_preserved"));
            if (PreservedCustomKeys.Count == 0)
            {
                sb.AppendLine("  " + Strings.T("rep_none_preserved"));
            }
            else
            {
                sb.AppendLine("  " + string.Join(", ", PreservedCustomKeys));
            }

            sb.AppendLine();
            sb.AppendLine(Strings.T("rep_sec_apps"));
            sb.AppendLine("  " + (string.IsNullOrEmpty(AppsSummary) ? Strings.T("rep_apps_missing") : AppsSummary));

            sb.AppendLine();
            sb.AppendLine(Strings.T("rep_sec_system"));
            sb.AppendLine("  " + (string.IsNullOrEmpty(SystemSummary) ? Strings.T("rep_sys_summary") : SystemSummary));
            return sb.ToString().TrimEnd();
        }
    }

    public static class ApolloConfigPlanner
    {
        public static readonly string[] AllowedEncoders = { "auto", "quicksync", "nvenc", "amdvce" };
        public const int DefaultBitrateKbps = 40000;
        public const int MinBitrateKbps = 5000;
        public const int MaxBitrateKbps = 200000;

        private static readonly KeyValuePair<string, string>[] BaseManagedPairs =
        {
            new KeyValuePair<string, string>("hevc_mode", "2"),
            new KeyValuePair<string, string>("install_steam_audio_drivers", "disabled"),
            new KeyValuePair<string, string>("headless_mode", "disabled"),
            new KeyValuePair<string, string>("double_refreshrate", "disabled"),
            new KeyValuePair<string, string>("dd_config_revert_on_disconnect", "enabled"),
            new KeyValuePair<string, string>("dd_config_revert_delay", "0"),
            new KeyValuePair<string, string>("qsv_preset", "medium"),
            new KeyValuePair<string, string>("qp", "16"),
            new KeyValuePair<string, string>("fec_percentage", "20"),
            new KeyValuePair<string, string>("min_threads", "2"),
            new KeyValuePair<string, string>("ping_timeout", "2500")
        };

        private static Dictionary<string, string> ParseFirstAssignments(string confContent)
        {
            var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrEmpty(confContent)) return dict;

            string[] lines = confContent.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i] ?? "";
                if (i == 0 && line.Length > 0 && line[0] == '\uFEFF')
                {
                    line = line.Substring(1);
                }
                string trimmed = line.TrimStart(' ', '\t');
                if (string.IsNullOrEmpty(trimmed) || trimmed.StartsWith("#")) continue;

                int eq = trimmed.IndexOf('=');
                if (eq <= 0) continue;

                string key = trimmed.Substring(0, eq).Trim();
                if (string.IsNullOrEmpty(key)) continue;

                string valPart = trimmed.Substring(eq + 1);
                int commentIdx = valPart.IndexOf('#');
                if (commentIdx >= 0) valPart = valPart.Substring(0, commentIdx);
                string val = valPart.Trim();

                // Apollo 0.4.6 uses the first assignment when a key appears more than once.
                if (!dict.ContainsKey(key))
                {
                    dict[key] = val;
                }
            }
            return dict;
        }

        public static ApolloManagedOptions ReadCurrentSettings(string confContent)
        {
            var opts = new ApolloManagedOptions();
            var map = ParseFirstAssignments(confContent);

            string enc;
            if (map.TryGetValue("encoder", out enc) && !string.IsNullOrWhiteSpace(enc))
            {
                string norm = enc.Trim().ToLowerInvariant();
                if (AllowedEncoders.Contains(norm)) opts.Encoder = norm;
            }

            string br;
            int brVal;
            if (map.TryGetValue("max_bitrate", out br) && int.TryParse(br, out brVal) && brVal > 0)
            {
                opts.MaxBitrateKbps = brVal;
            }

            string lem;
            int lemVal;
            if (map.TryGetValue("lan_encryption_mode", out lem) && int.TryParse(lem, out lemVal) && lemVal != 0)
            {
                opts.LanEncryptionEnabled = true;
            }

            return opts;
        }

        public static bool ValidateOptions(ApolloManagedOptions options, out string errorMessage)
        {
            errorMessage = "";
            if (options == null)
            {
                errorMessage = "Options cannot be null.";
                return false;
            }
            string enc = (options.Encoder ?? "auto").Trim().ToLowerInvariant();
            if (!AllowedEncoders.Contains(enc))
            {
                errorMessage = "Unsupported encoder: " + options.Encoder;
                return false;
            }
            if (options.MaxBitrateKbps != 0 &&
                (options.MaxBitrateKbps < MinBitrateKbps || options.MaxBitrateKbps > MaxBitrateKbps))
            {
                errorMessage = string.Format("Bitrate must be 0 (default) or between {0} and {1} Kbps.", MinBitrateKbps, MaxBitrateKbps);
                return false;
            }
            return true;
        }

        public static ApolloConfigPreview BuildPreview(string confContent, string appsJsonContent, ApolloManagedOptions desired)
        {
            var opt = desired ?? new ApolloManagedOptions();
            string enc = (opt.Encoder ?? "auto").Trim().ToLowerInvariant();
            if (!AllowedEncoders.Contains(enc)) enc = "auto";

            var current = ParseFirstAssignments(confContent);
            var preview = new ApolloConfigPreview();
            var managedKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var pair in BaseManagedPairs)
            {
                AddChange(preview, managedKeys, current, pair.Key, pair.Value);
            }

            string desiredEncMode = opt.LanEncryptionEnabled ? "1" : "0";
            AddChange(preview, managedKeys, current, "lan_encryption_mode", desiredEncMode);

            if (!string.Equals(enc, "auto", StringComparison.Ordinal))
            {
                AddChange(preview, managedKeys, current, "encoder", enc);
            }

            // max_bitrate handling mirrors scripts/install.ps1 Merge-ApolloBitrateLimit
            managedKeys.Add("max_bitrate");
            string curBrRaw;
            bool hasBr = current.TryGetValue("max_bitrate", out curBrRaw);
            int curBrVal = 0;
            bool curBrValid = hasBr && int.TryParse(curBrRaw, out curBrVal) && curBrVal >= 0;

            if (opt.MaxBitrateKbps >= MinBitrateKbps && opt.MaxBitrateKbps <= MaxBitrateKbps)
            {
                string proposedBr = opt.MaxBitrateKbps.ToString();
                if (!hasBr)
                {
                    preview.Changes.Add(new ConfigChangeEntry { Key = "max_bitrate", CurrentValue = "", ProposedValue = proposedBr, Action = ConfigChangeAction.Add });
                }
                else if (string.Equals(curBrRaw, proposedBr, StringComparison.Ordinal))
                {
                    preview.Changes.Add(new ConfigChangeEntry { Key = "max_bitrate", CurrentValue = curBrRaw, ProposedValue = proposedBr, Action = ConfigChangeAction.Unchanged });
                }
                else
                {
                    preview.Changes.Add(new ConfigChangeEntry { Key = "max_bitrate", CurrentValue = curBrRaw, ProposedValue = proposedBr, Action = ConfigChangeAction.Update });
                }
            }
            else
            {
                if (!hasBr)
                {
                    preview.Changes.Add(new ConfigChangeEntry { Key = "max_bitrate", CurrentValue = "", ProposedValue = DefaultBitrateKbps.ToString(), Action = ConfigChangeAction.Add });
                }
                else if (curBrValid && curBrVal == 0)
                {
                    preview.Changes.Add(new ConfigChangeEntry { Key = "max_bitrate", CurrentValue = "0", ProposedValue = DefaultBitrateKbps.ToString(), Action = ConfigChangeAction.Update });
                }
                else
                {
                    preview.Changes.Add(new ConfigChangeEntry { Key = "max_bitrate", CurrentValue = curBrRaw, ProposedValue = curBrRaw, Action = ConfigChangeAction.Preserve });
                }
            }

            foreach (var k in current.Keys)
            {
                if (!managedKeys.Contains(k))
                {
                    preview.PreservedCustomKeys.Add(k);
                }
            }
            preview.PreservedCustomKeys.Sort(StringComparer.OrdinalIgnoreCase);

            preview.AppsSummary = BuildAppsSummary(appsJsonContent);
            preview.SystemSummary = Strings.T("rep_sys_summary");
            return preview;
        }

        private static void AddChange(ApolloConfigPreview preview, HashSet<string> managedKeys, Dictionary<string, string> current, string key, string proposed)
        {
            managedKeys.Add(key);
            string curVal;
            if (!current.TryGetValue(key, out curVal))
            {
                preview.Changes.Add(new ConfigChangeEntry { Key = key, CurrentValue = "", ProposedValue = proposed, Action = ConfigChangeAction.Add });
            }
            else if (string.Equals(curVal, proposed, StringComparison.OrdinalIgnoreCase))
            {
                preview.Changes.Add(new ConfigChangeEntry { Key = key, CurrentValue = curVal, ProposedValue = proposed, Action = ConfigChangeAction.Unchanged });
            }
            else
            {
                preview.Changes.Add(new ConfigChangeEntry { Key = key, CurrentValue = curVal, ProposedValue = proposed, Action = ConfigChangeAction.Update });
            }
        }

        private static string BuildAppsSummary(string appsJsonContent)
        {
            if (string.IsNullOrWhiteSpace(appsJsonContent))
                return Strings.T("rep_apps_missing");

            var blocks = Regex.Matches(appsJsonContent, @"\{[^{}]*""virtual-display""\s*:\s*true[^{}]*\}", RegexOptions.Singleline | RegexOptions.IgnoreCase);
            if (blocks.Count > 0)
            {
                var mName = Regex.Match(blocks[0].Value, @"""name""\s*:\s*""([^""]+)""");
                string profileName = mName.Success ? mName.Groups[1].Value : "TetherDisplay";
                return Strings.F("rep_apps_preserve_fmt", profileName);
            }
            return Strings.T("rep_apps_add");
        }

        public static string BuildInstallScriptArgs(ApolloManagedOptions options)
        {
            var opt = options ?? new ApolloManagedOptions();
            string err;
            if (!ValidateOptions(opt, out err))
                throw new ArgumentException(err);

            string enc = (opt.Encoder ?? "auto").Trim().ToLowerInvariant();
            var sb = new StringBuilder();
            sb.Append("-Encoder ").Append(enc);
            if (opt.MaxBitrateKbps >= MinBitrateKbps && opt.MaxBitrateKbps <= MaxBitrateKbps)
            {
                sb.Append(" -MaxBitrate ").Append(opt.MaxBitrateKbps);
            }
            if (opt.LanEncryptionEnabled)
            {
                sb.Append(" -EnableLanEncryption");
            }
            return sb.ToString();
        }
    }
}
