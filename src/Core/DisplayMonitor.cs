using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;

namespace TetherDisplay.Core
{
    public sealed class DisplayLayoutSnapshot
    {
        internal object Paths { get; set; }
        internal object Modes { get; set; }
        public List<DisplayInfo> Displays { get; set; }
        public DisplayTopology Topology { get; set; }
    }

    public static class DisplayMonitor
    {
        private const int DISPLAY_DEVICE_ACTIVE = 0x00000001;
        private const int DISPLAY_DEVICE_PRIMARY_DEVICE = 0x00000004;
        private const int ENUM_CURRENT_SETTINGS = -1;
        private const uint MONITOR_DEFAULTTONEAREST = 2;
        private const int MDT_EFFECTIVE_DPI = 0;

        private const uint QDC_ONLY_ACTIVE_PATHS = 0x00000002;
        private const uint QDC_DATABASE_CURRENT = 0x00000004;
        private const uint SDC_TOPOLOGY_INTERNAL = 0x00000001;
        private const uint SDC_TOPOLOGY_CLONE = 0x00000002;
        private const uint SDC_TOPOLOGY_EXTEND = 0x00000004;
        private const uint SDC_TOPOLOGY_EXTERNAL = 0x00000008;
        private const uint SDC_APPLY = 0x00000080;
        private const uint SDC_USE_SUPPLIED_DISPLAY_CONFIG = 0x00000020;
        private const uint SDC_ALLOW_CHANGES = 0x00000400;
        private const int DISPLAYCONFIG_DEVICE_INFO_GET_TARGET_NAME = 2;
        private const int DISPLAYCONFIG_DEVICE_INFO_GET_ADAPTER_NAME = 4;
        private const int DM_POSITION = 0x00000020;
        private const uint CDS_UPDATEREGISTRY = 0x00000001;
        private const uint CDS_NORESET = 0x10000000;

        [DllImport("user32.dll", CharSet = CharSet.Ansi)]
        private static extern int ChangeDisplaySettingsEx(string lpszDeviceName, ref DEVMODE lpDevMode, IntPtr hwnd, uint dwflags, IntPtr lParam);

        [DllImport("user32.dll", CharSet = CharSet.Ansi)]
        private static extern int ChangeDisplaySettingsEx(string lpszDeviceName, IntPtr lpDevMode, IntPtr hwnd, uint dwflags, IntPtr lParam);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
        private struct DISPLAY_DEVICE
        {
            public int cb;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string DeviceName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
            public string DeviceString;
            public int StateFlags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
            public string DeviceID;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
            public string DeviceKey;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
        private struct DEVMODE
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string dmDeviceName;
            public short dmSpecVersion;
            public short dmDriverVersion;
            public short dmSize;
            public short dmDriverExtra;
            public int dmFields;
            public int dmPositionX;
            public int dmPositionY;
            public int dmDisplayOrientation;
            public int dmDisplayFixedOutput;
            public short dmColor;
            public short dmDuplex;
            public short dmYResolution;
            public short dmTTOption;
            public short dmCollate;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string dmFormName;
            public short dmLogPixels;
            public int dmBitsPerPel;
            public int dmPelsWidth;
            public int dmPelsHeight;
            public int dmDisplayFlags;
            public int dmDisplayFrequency;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT
        {
            public int X;
            public int Y;
        }

        [DllImport("user32.dll", CharSet = CharSet.Ansi)]
        private static extern bool EnumDisplayDevices(string lpDevice, uint iDevNum, ref DISPLAY_DEVICE lpDisplayDevice, uint dwFlags);

        [DllImport("user32.dll", CharSet = CharSet.Ansi)]
        private static extern bool EnumDisplaySettings(string lpszDeviceName, int iModeNum, ref DEVMODE lpDevMode);

        [DllImport("user32.dll")]
        private static extern IntPtr MonitorFromPoint(POINT pt, uint dwFlags);

        [DllImport("shcore.dll")]
        private static extern int GetDpiForMonitor(IntPtr hmonitor, int dpiType, out uint dpiX, out uint dpiY);

        [StructLayout(LayoutKind.Sequential)]
        private struct LUID
        {
            public uint LowPart;
            public int HighPart;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct DISPLAYCONFIG_RATIONAL
        {
            public uint Numerator;
            public uint Denominator;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct DISPLAYCONFIG_PATH_SOURCE_INFO
        {
            public LUID adapterId;
            public uint id;
            public uint modeInfoIdx;
            public uint statusFlags;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct DISPLAYCONFIG_PATH_TARGET_INFO
        {
            public LUID adapterId;
            public uint id;
            public uint modeInfoIdx;
            public uint outputTechnology;
            public uint rotation;
            public uint scaling;
            public DISPLAYCONFIG_RATIONAL refreshRate;
            public uint scanLineOrdering;
            public int targetAvailable;
            public uint statusFlags;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct DISPLAYCONFIG_PATH_INFO
        {
            public DISPLAYCONFIG_PATH_SOURCE_INFO sourceInfo;
            public DISPLAYCONFIG_PATH_TARGET_INFO targetInfo;
            public uint flags;
        }

        // Fixed 64-byte opaque payload layout matching Win32 DISPLAYCONFIG_MODE_INFO on x86/x64.
        [StructLayout(LayoutKind.Sequential)]
        private struct DISPLAYCONFIG_MODE_INFO
        {
            public uint infoType;
            public uint id;
            public LUID adapterId;
            public ulong modeData0;
            public ulong modeData1;
            public ulong modeData2;
            public ulong modeData3;
            public ulong modeData4;
            public ulong modeData5;
        }

        [DllImport("user32.dll")]
        private static extern int GetDisplayConfigBufferSizes(
            uint flags,
            out uint numPathArrayElements,
            out uint numModeInfoArrayElements);

        [DllImport("user32.dll")]
        private static extern int QueryDisplayConfig(
            uint flags,
            ref uint numPathArrayElements,
            [Out] DISPLAYCONFIG_PATH_INFO[] pathArray,
            ref uint numModeInfoArrayElements,
            [Out] DISPLAYCONFIG_MODE_INFO[] modeInfoArray,
            out uint currentTopologyId);

        [DllImport("user32.dll")]
        private static extern int QueryDisplayConfig(
            uint flags,
            ref uint numPathArrayElements,
            [Out] DISPLAYCONFIG_PATH_INFO[] pathArray,
            ref uint numModeInfoArrayElements,
            [Out] DISPLAYCONFIG_MODE_INFO[] modeInfoArray,
            IntPtr currentTopologyId);

        [StructLayout(LayoutKind.Sequential)]
        private struct DISPLAYCONFIG_DEVICE_INFO_HEADER
        {
            public int type;
            public uint size;
            public LUID adapterId;
            public uint id;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct DISPLAYCONFIG_TARGET_DEVICE_NAME
        {
            public DISPLAYCONFIG_DEVICE_INFO_HEADER header;
            public uint flags;
            public uint outputTechnology;
            public ushort edidManufactureId;
            public ushort edidProductCodeId;
            public uint connectorInstance;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)]
            public string monitorFriendlyDeviceName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
            public string monitorDevicePath;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct DISPLAYCONFIG_ADAPTER_NAME
        {
            public DISPLAYCONFIG_DEVICE_INFO_HEADER header;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
            public string adapterDevicePath;
        }

        [DllImport("user32.dll")]
        private static extern int SetDisplayConfig(
            uint numPathArrayElements,
            [In] DISPLAYCONFIG_PATH_INFO[] pathArray,
            uint numModeInfoArrayElements,
            [In] DISPLAYCONFIG_MODE_INFO[] modeInfoArray,
            uint flags);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int DisplayConfigGetDeviceInfo(ref DISPLAYCONFIG_TARGET_DEVICE_NAME requestPacket);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int DisplayConfigGetDeviceInfo(ref DISPLAYCONFIG_ADAPTER_NAME requestPacket);

        public static DisplayTopology GetCurrentTopology()
        {
            try
            {
                uint pathCount, modeCount;
                int err = GetDisplayConfigBufferSizes(QDC_DATABASE_CURRENT, out pathCount, out modeCount);
                if (err != 0) return DisplayTopology.Unknown;

                var paths = new DISPLAYCONFIG_PATH_INFO[pathCount];
                var modes = new DISPLAYCONFIG_MODE_INFO[modeCount];
                uint topologyId;
                err = QueryDisplayConfig(QDC_DATABASE_CURRENT, ref pathCount, paths, ref modeCount, modes, out topologyId);
                if (err != 0) return DisplayTopology.Unknown;

                if (topologyId == SDC_TOPOLOGY_INTERNAL) return DisplayTopology.Internal;
                if (topologyId == SDC_TOPOLOGY_CLONE) return DisplayTopology.Clone;
                if (topologyId == SDC_TOPOLOGY_EXTEND) return DisplayTopology.Extend;
                if (topologyId == SDC_TOPOLOGY_EXTERNAL) return DisplayTopology.External;
                return DisplayTopology.Unknown;
            }
            catch
            {
                return DisplayTopology.Unknown;
            }
        }

        public static bool IsApolloExtended(DisplayTopology topology, DisplayInfo primary, DisplayInfo apolloVirtual)
        {
            if (topology != DisplayTopology.Extend || primary == null || apolloVirtual == null)
                return false;
            return (primary.PosX != apolloVirtual.PosX || primary.PosY != apolloVirtual.PosY);
        }

        public static bool IsApolloIndependentOfAllPhysical(List<DisplayInfo> displays)
        {
            if (displays == null) return false;
            var apollo = displays.FirstOrDefault(d => d != null && d.IsApolloVirtual);
            if (apollo == null) return false;
            var physicals = displays.Where(d => d != null && !d.IsApolloVirtual).ToList();
            if (physicals.Count == 0) return false;
            return physicals.All(p => p.PosX != apollo.PosX || p.PosY != apollo.PosY);
        }

        public static bool IsApolloCcdTarget(string friendlyName, string targetPath, string adapterPath, IEnumerable<string> vdaTokens)
        {
            if ((!string.IsNullOrEmpty(friendlyName) &&
                    (friendlyName.IndexOf("SudoMaker", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     friendlyName.IndexOf("sudovda", StringComparison.OrdinalIgnoreCase) >= 0)) ||
                (!string.IsNullOrEmpty(targetPath) &&
                    (targetPath.IndexOf("SudoMaker", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     targetPath.IndexOf("sudovda", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     targetPath.IndexOf("DISPLAY#SMK", StringComparison.OrdinalIgnoreCase) >= 0)) ||
                (!string.IsNullOrEmpty(adapterPath) &&
                    (adapterPath.IndexOf("SudoMaker", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     adapterPath.IndexOf("sudovda", StringComparison.OrdinalIgnoreCase) >= 0)))
            {
                return true;
            }

            if (vdaTokens != null && !string.IsNullOrEmpty(adapterPath))
            {
                foreach (string tok in vdaTokens)
                {
                    if (!string.IsNullOrEmpty(tok) &&
                        adapterPath.IndexOf(tok, StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        public static bool TryGetActiveCcdPaths(out List<CcdPathSummary> summaries)
        {
            summaries = new List<CcdPathSummary>();
            try
            {
                DISPLAYCONFIG_PATH_INFO[] paths = null;
                uint pathCount = 0;
                bool queried = false;
                for (int attempt = 0; attempt < 3; attempt++)
                {
                    uint modeCount;
                    int err = GetDisplayConfigBufferSizes(QDC_ONLY_ACTIVE_PATHS, out pathCount, out modeCount);
                    if (err != 0 || pathCount == 0) return false;

                    paths = new DISPLAYCONFIG_PATH_INFO[pathCount];
                    var modes = new DISPLAYCONFIG_MODE_INFO[modeCount];
                    err = QueryDisplayConfig(QDC_ONLY_ACTIVE_PATHS, ref pathCount, paths, ref modeCount, modes, IntPtr.Zero);
                    if (err == ERROR_INSUFFICIENT_BUFFER) continue;
                    if (err != 0) return false;
                    queried = true;
                    break;
                }
                if (!queried || paths == null) return false;

                var vdaTokens = new List<string>();
                foreach (string instanceId in ApolloController.GetSudoVdaInstanceIds())
                {
                    if (!string.IsNullOrEmpty(instanceId))
                    {
                        vdaTokens.Add(instanceId.Replace('\\', '#'));
                    }
                }

                for (uint i = 0; i < pathCount; i++)
                {
                    var p = paths[i];
                    string friendlyName = "";
                    string targetPath = "";
                    string adapterPath = "";

                    var targetInfo = new DISPLAYCONFIG_TARGET_DEVICE_NAME();
                    targetInfo.header.type = DISPLAYCONFIG_DEVICE_INFO_GET_TARGET_NAME;
                    targetInfo.header.size = (uint)Marshal.SizeOf(typeof(DISPLAYCONFIG_TARGET_DEVICE_NAME));
                    targetInfo.header.adapterId = p.targetInfo.adapterId;
                    targetInfo.header.id = p.targetInfo.id;
                    if (DisplayConfigGetDeviceInfo(ref targetInfo) == 0)
                    {
                        friendlyName = targetInfo.monitorFriendlyDeviceName ?? "";
                        targetPath = targetInfo.monitorDevicePath ?? "";
                    }

                    var adapterInfo = new DISPLAYCONFIG_ADAPTER_NAME();
                    adapterInfo.header.type = DISPLAYCONFIG_DEVICE_INFO_GET_ADAPTER_NAME;
                    adapterInfo.header.size = (uint)Marshal.SizeOf(typeof(DISPLAYCONFIG_ADAPTER_NAME));
                    adapterInfo.header.adapterId = p.targetInfo.adapterId;
                    adapterInfo.header.id = 0;
                    if (DisplayConfigGetDeviceInfo(ref adapterInfo) == 0)
                    {
                        adapterPath = adapterInfo.adapterDevicePath ?? "";
                    }

                    bool isApollo = IsApolloCcdTarget(friendlyName, targetPath, adapterPath, vdaTokens);

                    summaries.Add(new CcdPathSummary
                    {
                        SourceAdapterLow = p.sourceInfo.adapterId.LowPart,
                        SourceAdapterHigh = p.sourceInfo.adapterId.HighPart,
                        SourceId = p.sourceInfo.id,
                        IsApolloTarget = isApollo
                    });
                }
                return true;
            }
            catch
            {
                summaries = new List<CcdPathSummary>();
                return false;
            }
        }

        public static List<CcdPathSummary> GetActiveCcdPaths()
        {
            List<CcdPathSummary> summaries;
            return TryGetActiveCcdPaths(out summaries) ? summaries : new List<CcdPathSummary>();
        }

        public static bool HasSharedApolloCcdSource(List<CcdPathSummary> activePaths)
        {
            if (activePaths == null || activePaths.Count == 0) return false;
            var apolloPaths = activePaths.Where(p => p != null && p.IsApolloTarget).ToList();
            var physPaths = activePaths.Where(p => p != null && !p.IsApolloTarget).ToList();
            if (apolloPaths.Count == 0 || physPaths.Count == 0) return false;

            foreach (var ap in apolloPaths)
            {
                foreach (var ph in physPaths)
                {
                    if (ap.SourceAdapterLow == ph.SourceAdapterLow &&
                        ap.SourceAdapterHigh == ph.SourceAdapterHigh &&
                        ap.SourceId == ph.SourceId)
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        public static bool HasIndependentApolloCcdSource(List<CcdPathSummary> activePaths)
        {
            if (activePaths == null || activePaths.Count == 0) return false;
            var apolloPaths = activePaths.Where(p => p != null && p.IsApolloTarget).ToList();
            var physPaths = activePaths.Where(p => p != null && !p.IsApolloTarget).ToList();
            if (apolloPaths.Count == 0 || physPaths.Count == 0) return false;

            foreach (var ap in apolloPaths)
            {
                foreach (var ph in physPaths)
                {
                    if (ap.SourceAdapterLow == ph.SourceAdapterLow &&
                        ap.SourceAdapterHigh == ph.SourceAdapterHigh &&
                        ap.SourceId == ph.SourceId)
                    {
                        return false;
                    }
                }
            }
            return true;
        }

        public static bool PreservesPhysicalDisplays(List<DisplayInfo> before, List<DisplayInfo> after)
        {
            if (before == null) return true;
            if (after == null) return false;

            var beforePhys = before.Where(d => d != null && !d.IsApolloVirtual).ToList();
            if (beforePhys.Count == 0) return true;

            var afterPhys = after.Where(d => d != null && !d.IsApolloVirtual).ToList();
            if (afterPhys.Count < beforePhys.Count) return false;

            foreach (var prev in beforePhys)
            {
                bool matched = afterPhys.Any(cur =>
                    (!string.IsNullOrEmpty(prev.DeviceId) && string.Equals(prev.DeviceId, cur.DeviceId, StringComparison.OrdinalIgnoreCase)) ||
                    (!string.IsNullOrEmpty(prev.DeviceName) && string.Equals(prev.DeviceName, cur.DeviceName, StringComparison.OrdinalIgnoreCase)));
                if (!matched) return false;
            }
            return true;
        }

        private const int ERROR_INSUFFICIENT_BUFFER = 122;

        private static DisplayLayoutSnapshot CaptureActiveSnapshot(List<DisplayInfo> currentDisplays, DisplayTopology currentTopology)
        {
            for (int attempt = 0; attempt < 3; attempt++)
            {
                uint pathCount, modeCount;
                int err = GetDisplayConfigBufferSizes(QDC_ONLY_ACTIVE_PATHS, out pathCount, out modeCount);
                if (err != 0) return null;

                var paths = new DISPLAYCONFIG_PATH_INFO[pathCount];
                var modes = new DISPLAYCONFIG_MODE_INFO[modeCount];
                err = QueryDisplayConfig(QDC_ONLY_ACTIVE_PATHS, ref pathCount, paths, ref modeCount, modes, IntPtr.Zero);
                if (err == ERROR_INSUFFICIENT_BUFFER) continue;
                if (err != 0) return null;

                Array.Resize(ref paths, (int)pathCount);
                Array.Resize(ref modes, (int)modeCount);

                return new DisplayLayoutSnapshot
                {
                    Paths = paths,
                    Modes = modes,
                    Displays = currentDisplays != null ? new List<DisplayInfo>(currentDisplays) : new List<DisplayInfo>(),
                    Topology = currentTopology
                };
            }
            return null;
        }

        public static ActionResult RestoreDisplaySnapshot(DisplayLayoutSnapshot snapshot)
        {
            if (snapshot == null)
                return new ActionResult { Success = false, Message = "No display layout snapshot available." };

            var paths = snapshot.Paths as DISPLAYCONFIG_PATH_INFO[];
            var modes = snapshot.Modes as DISPLAYCONFIG_MODE_INFO[];
            if (paths == null || paths.Length == 0 || modes == null)
                return new ActionResult { Success = false, Message = "Display layout snapshot is incomplete." };

            try
            {
                int err = SetDisplayConfig(
                    (uint)paths.Length,
                    paths,
                    (uint)modes.Length,
                    modes,
                    SDC_APPLY | SDC_USE_SUPPLIED_DISPLAY_CONFIG | SDC_ALLOW_CHANGES);

                if (err != 0)
                    return new ActionResult { Success = false, Message = "SetDisplayConfig restore failed (Win32 error " + err + ")." };

                return new ActionResult { Success = true, Message = "Previous display layout restored." };
            }
            catch (Exception ex)
            {
                return new ActionResult { Success = false, Message = "Display restore failed: " + ex.Message };
            }
        }

        public static bool CanAttemptExtend(DisplayInfo beforePrimary, DisplayInfo beforeApollo, List<CcdPathSummary> beforeCcd)
        {
            bool hasPhysical = beforePrimary != null || (beforeCcd != null && beforeCcd.Any(p => p != null && !p.IsApolloTarget));
            bool hasApollo = beforeApollo != null || (beforeCcd != null && beforeCcd.Any(p => p != null && p.IsApolloTarget));
            return hasPhysical && hasApollo;
        }

        public static DisplayPlacementSide ParsePlacementSide(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return DisplayPlacementSide.Right;
            switch (raw.Trim().ToLowerInvariant())
            {
                case "left": return DisplayPlacementSide.Left;
                case "top": return DisplayPlacementSide.Top;
                case "bottom": return DisplayPlacementSide.Bottom;
                default: return DisplayPlacementSide.Right;
            }
        }

        public static void ComputePlacementOrigin(DisplayInfo primary, DisplayInfo target, DisplayPlacementSide side, out int posX, out int posY)
        {
            int px = primary != null ? primary.PosX : 0;
            int py = primary != null ? primary.PosY : 0;
            int pw = primary != null && primary.Width > 0 ? primary.Width : 1920;
            int ph = primary != null && primary.Height > 0 ? primary.Height : 1080;
            int tw = target != null && target.Width > 0 ? target.Width : 1920;
            int th = target != null && target.Height > 0 ? target.Height : 1080;

            switch (side)
            {
                case DisplayPlacementSide.Left:
                    posX = px - tw;
                    posY = py;
                    break;
                case DisplayPlacementSide.Top:
                    posX = px;
                    posY = py - th;
                    break;
                case DisplayPlacementSide.Bottom:
                    posX = px;
                    posY = py + ph;
                    break;
                default:
                    posX = px + pw;
                    posY = py;
                    break;
            }
        }

        public static bool TryPositionApolloDisplay(DisplayInfo primary, DisplayInfo apollo, DisplayPlacementSide side)
        {
            if (primary == null || apollo == null || string.IsNullOrWhiteSpace(apollo.DeviceName)) return false;
            try
            {
                DEVMODE dm = new DEVMODE();
                dm.dmSize = (short)Marshal.SizeOf(typeof(DEVMODE));
                if (!EnumDisplaySettings(apollo.DeviceName, ENUM_CURRENT_SETTINGS, ref dm)) return false;

                int targetX, targetY;
                ComputePlacementOrigin(primary, apollo, side, out targetX, out targetY);
                if (dm.dmPositionX == targetX && dm.dmPositionY == targetY) return true;

                dm.dmPositionX = targetX;
                dm.dmPositionY = targetY;
                dm.dmFields = DM_POSITION;
                int stageRes = ChangeDisplaySettingsEx(apollo.DeviceName, ref dm, IntPtr.Zero, CDS_UPDATEREGISTRY | CDS_NORESET, IntPtr.Zero);
                if (stageRes != 0) return false;
                int applyRes = ChangeDisplaySettingsEx(null, IntPtr.Zero, IntPtr.Zero, 0, IntPtr.Zero);
                return applyRes == 0;
            }
            catch
            {
                return false;
            }
        }

        public static ActionResult TryExtendApolloDisplay(out DisplayLayoutSnapshot previousSnapshot)
        {
            return TryExtendApolloDisplay(DisplayPlacementSide.Right, out previousSnapshot);
        }

        public static ActionResult TryExtendApolloDisplay(DisplayPlacementSide preferredSide, out DisplayLayoutSnapshot previousSnapshot)
        {
            previousSnapshot = null;
            List<DisplayInfo> beforeDisplays = GetActiveDisplays();
            DisplayInfo beforePrimary, beforeApollo;
            List<DisplayInfo> beforeOtherPhys;
            ClassifyDisplays(beforeDisplays, out beforePrimary, out beforeApollo, out beforeOtherPhys);

            List<CcdPathSummary> beforeCcd;
            bool beforeCcdQueryOk = TryGetActiveCcdPaths(out beforeCcd);

            if (!CanAttemptExtend(beforePrimary, beforeApollo, beforeCcdQueryOk ? beforeCcd : null))
            {
                return new ActionResult
                {
                    Success = false,
                    Message = Strings.CurrentLang == "tr"
                        ? "Genişletmek için hem fiziksel ana ekran hem Apollo sanal ekranı bağlı olmalıdır."
                        : "Both a physical display and the Apollo virtual display must be attached to extend."
                };
            }

            DisplayTopology beforeTopology = GetCurrentTopology();
            bool beforeCcdOk = beforeCcdQueryOk && HasIndependentApolloCcdSource(beforeCcd);
            if (IsApolloExtended(beforeTopology, beforePrimary, beforeApollo) &&
                IsApolloIndependentOfAllPhysical(beforeDisplays) &&
                beforeCcdOk)
            {
                return new ActionResult
                {
                    Success = true,
                    Message = Strings.CurrentLang == "tr"
                        ? "Apollo sanal ekranı zaten Genişlet (Extend) modunda."
                        : "Apollo virtual display is already extended."
                };
            }

            DisplayLayoutSnapshot snap = CaptureActiveSnapshot(beforeDisplays, beforeTopology);
            if (snap == null)
            {
                return new ActionResult
                {
                    Success = false,
                    Message = Strings.CurrentLang == "tr"
                        ? "Mevcut ekran düzeni yedeklenemedi — güvenli kalmak için değişiklik yapılmadı."
                        : "Could not capture current display layout — no changes were made."
                };
            }

            try
            {
                int err = SetDisplayConfig(0, null, 0, null, SDC_TOPOLOGY_EXTEND | SDC_APPLY);
                if (err != 0)
                {
                    return new ActionResult
                    {
                        Success = false,
                        Message = "SetDisplayConfig (Extend) failed (Win32 error " + err + ")."
                    };
                }
            }
            catch (Exception ex)
            {
                return new ActionResult
                {
                    Success = false,
                    Message = "SetDisplayConfig (Extend) error: " + ex.Message
                };
            }

            // Re-query Windows (with brief polling) to confirm Apollo is actually extended AND all physical displays were preserved.
            bool verified = false;
            DisplayInfo verifiedPrimary = null;
            DisplayInfo verifiedApollo = null;
            for (int attempt = 0; attempt < 5; attempt++)
            {
                System.Threading.Thread.Sleep(350);
                List<DisplayInfo> afterDisplays = GetActiveDisplays();
                DisplayInfo afterPrimary, afterApollo;
                List<DisplayInfo> afterOtherPhys;
                ClassifyDisplays(afterDisplays, out afterPrimary, out afterApollo, out afterOtherPhys);
                DisplayTopology afterTopology = GetCurrentTopology();
                List<CcdPathSummary> afterCcd;
                bool afterCcdOk = TryGetActiveCcdPaths(out afterCcd) && HasIndependentApolloCcdSource(afterCcd);

                if (IsApolloExtended(afterTopology, afterPrimary, afterApollo) &&
                    IsApolloIndependentOfAllPhysical(afterDisplays) &&
                    afterCcdOk &&
                    PreservesPhysicalDisplays(beforeDisplays, afterDisplays))
                {
                    verified = true;
                    verifiedPrimary = afterPrimary;
                    verifiedApollo = afterApollo;
                    break;
                }
            }

            if (verified && verifiedPrimary != null && verifiedApollo != null)
            {
                TryPositionApolloDisplay(verifiedPrimary, verifiedApollo, preferredSide);
            }

            if (!verified)
            {
                ActionResult revert = RestoreDisplaySnapshot(snap);
                if (!revert.Success)
                {
                    // Return the snapshot so the UI can keep the app open and let the user retry restore.
                    previousSnapshot = snap;
                }
                return new ActionResult
                {
                    Success = false,
                    Message = Strings.CurrentLang == "tr"
                        ? ("Genişletme doğrulanamadı — önceki ekran düzeni geri yükleme: " + (revert.Success ? "OK" : revert.Message))
                        : ("Extend verification failed — restore previous layout: " + (revert.Success ? "OK" : revert.Message))
                };
            }

            previousSnapshot = snap;
            return new ActionResult
            {
                Success = true,
                Message = Strings.CurrentLang == "tr"
                    ? "Apollo sanal ekranı genişletildi — 15 sn içinde onaylayın veya geri alın."
                    : "Apollo virtual display extended — confirm within 15s or it will revert."
            };
        }

        public static List<DisplayInfo> GetActiveDisplays()
        {
            var list = new List<DisplayInfo>();
            var dd = new DISPLAY_DEVICE();
            dd.cb = Marshal.SizeOf(typeof(DISPLAY_DEVICE));

            for (uint i = 0; EnumDisplayDevices(null, i, ref dd, 0); i++)
            {
                if ((dd.StateFlags & DISPLAY_DEVICE_ACTIVE) != 0)
                {
                    var dm = new DEVMODE();
                    dm.dmSize = (short)Marshal.SizeOf(typeof(DEVMODE));
                    if (EnumDisplaySettings(dd.DeviceName, ENUM_CURRENT_SETTINGS, ref dm))
                    {
                        int dpiPct = 100;
                        try
                        {
                            var pt = new POINT
                            {
                                X = dm.dmPositionX + (dm.dmPelsWidth / 2),
                                Y = dm.dmPositionY + (dm.dmPelsHeight / 2)
                            };
                            IntPtr hMon = MonitorFromPoint(pt, MONITOR_DEFAULTTONEAREST);
                            if (hMon != IntPtr.Zero)
                            {
                                uint dx, dy;
                                if (GetDpiForMonitor(hMon, MDT_EFFECTIVE_DPI, out dx, out dy) == 0 && dx > 0)
                                {
                                    dpiPct = (int)Math.Round(dx / 96.0 * 100.0);
                                }
                            }
                        }
                        catch
                        {
                            dpiPct = 100;
                        }

                        bool isPrimary = (dd.StateFlags & DISPLAY_DEVICE_PRIMARY_DEVICE) != 0;
                        bool isApolloVirtual =
                            (!string.IsNullOrEmpty(dd.DeviceString) && dd.DeviceString.IndexOf("SudoMaker", StringComparison.OrdinalIgnoreCase) >= 0) ||
                            (!string.IsNullOrEmpty(dd.DeviceID) && dd.DeviceID.IndexOf("sudovda", StringComparison.OrdinalIgnoreCase) >= 0);

                        list.Add(new DisplayInfo
                        {
                            DeviceName = dd.DeviceName,
                            AdapterName = dd.DeviceString,
                            DeviceId = dd.DeviceID,
                            Width = dm.dmPelsWidth,
                            Height = dm.dmPelsHeight,
                            RefreshRateHz = dm.dmDisplayFrequency,
                            PosX = dm.dmPositionX,
                            PosY = dm.dmPositionY,
                            DpiPercent = dpiPct,
                            IsPrimary = isPrimary,
                            IsApolloVirtual = isApolloVirtual,
                            IsPhysicalExternal = !isPrimary && !isApolloVirtual
                        });
                    }
                }
                dd.cb = Marshal.SizeOf(typeof(DISPLAY_DEVICE));
            }
            return list;
        }

        public static void ClassifyDisplays(
            List<DisplayInfo> allDisplays,
            out DisplayInfo primary,
            out DisplayInfo apolloVirtual,
            out List<DisplayInfo> otherPhysical)
        {
            primary = null;
            apolloVirtual = null;
            otherPhysical = new List<DisplayInfo>();
            if (allDisplays == null) return;

            foreach (var d in allDisplays)
            {
                if (d.IsApolloVirtual && apolloVirtual == null)
                {
                    apolloVirtual = d;
                }
                else if (d.IsPrimary && primary == null)
                {
                    primary = d;
                }
                else if (!d.IsApolloVirtual)
                {
                    otherPhysical.Add(d);
                }
            }

            if (primary == null && otherPhysical.Count > 0)
            {
                primary = otherPhysical[0];
                otherPhysical.RemoveAt(0);
            }
        }
    }
}
