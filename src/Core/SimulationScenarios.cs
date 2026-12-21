using System;
using System.Collections.Generic;

namespace TetherDisplay.Core
{
    public static class SimulationScenarios
    {
        public static readonly string[] AllScenarioNames =
        {
            "disconnected",
            "apollo-off",
            "instant-off",
            "sudovda-missing",
            "usb-enc-warn",
            "multi-adb",
            "apipa",
            "stalled-usb",
            "subnet-mismatch-static",
            "multi-usb",
            "ready-pair",
            "clone",
            "extended",
            "stale-vda",
            "dpi-low",
            "vpn-active",
            "thermal-high"
        };

        public static string[] GetScenarioNames()
        {
            return (string[])AllScenarioNames.Clone();
        }

        private static DisplayInfo MakePrimary()
        {
            return new DisplayInfo
            {
                DeviceName = @"\\.\DISPLAY1",
                AdapterName = "Simulated Display Adapter",
                DeviceId = "SIM-PRIMARY",
                Width = 1920,
                Height = 1080,
                RefreshRateHz = 144,
                PosX = 0,
                PosY = 0,
                DpiPercent = 125,
                IsPrimary = true
            };
        }

        private static DisplayInfo MakeVirtual(int posX, int dpiPercent)
        {
            return new DisplayInfo
            {
                DeviceName = @"\\.\DISPLAY2",
                AdapterName = "SudoMaker Virtual Display Adapter",
                DeviceId = "DISPLAY\\SMKD1CE\\SIM",
                Width = 2340,
                Height = 1080,
                RefreshRateHz = 120,
                PosX = posX,
                PosY = 0,
                DpiPercent = dpiPercent,
                IsApolloVirtual = true
            };
        }

        private static ApolloStatus MakeHealthyApollo(bool sessionActive)
        {
            return new ApolloStatus
            {
                Installed = true,
                Running = true,
                ServiceState = "Running",
                HostName = "SIM-PC",
                VirtualProfileName = "TetherDisplay",
                HasActiveStreamSession = sessionActive,
                InstantDisconnectConfigured = true,
                LanEncryptionMode = 0,
                SudoVdaPresent = true,
                SudoVdaErrorCode = 0
            };
        }

        private static UsbNetworkStatus MakeHealthyUsb()
        {
            return new UsbNetworkStatus
            {
                Found = true,
                AdapterName = "Ethernet Sim",
                Description = "Simulated Remote NDIS USB Device",
                IpAddress = "192.0.2.100",
                IPv4Mask = "255.255.255.0",
                IsApipa = false,
                IsStaticIp = false,
                HasDefaultGateway = true,
                InterfaceMetric = 9999,
                LinkSpeedBps = 425900000,
                IsLinkReachable = true
            };
        }

        private static AndroidDeviceStatus MakeConnectedAndroid(bool streaming)
        {
            var dev = new AndroidDeviceStatus
            {
                AdbFound = true,
                AdbPath = "adb.exe",
                Connected = true,
                Serial = "SIM-DEVICE-01",
                Manufacturer = "Generic",
                Model = "SimPhone 120Hz",
                AndroidVersion = "16",
                ApiLevel = "36",
                ScreenSize = "2340x1080",
                BatteryLevel = 88,
                BatteryTempC = 31.2,
                BrightnessPercent = 38,
                PhoneUsbIp = "192.0.2.10",
                PhoneUsbPrefixLength = 24,
                IsArtemisInstalled = true,
                IsArtemisStreaming = streaming
            };
            dev.AvailableDevices.Add(new AdbDeviceEntry
            {
                Serial = "SIM-DEVICE-01",
                State = "device",
                Model = "SimPhone 120Hz"
            });
            return dev;
        }

        private static AndroidDeviceStatus MakeDisconnectedAndroid()
        {
            return new AndroidDeviceStatus
            {
                AdbFound = true,
                AdbPath = "adb.exe",
                Connected = false
            };
        }

        public static bool TryBuildScenario(string name, out SystemSnapshot snapshot, out bool adbEnabled)
        {
            snapshot = null;
            adbEnabled = false;
            if (string.IsNullOrWhiteSpace(name)) return false;

            string key = name.Trim().ToLowerInvariant();
            var snap = new SystemSnapshot
            {
                PrimaryDisplay = MakePrimary(),
                Topology = DisplayTopology.Internal,
                CcdQuerySucceeded = true,
                Apollo = MakeHealthyApollo(false),
                UsbNetwork = new UsbNetworkStatus { Found = false },
                Android = MakeDisconnectedAndroid()
            };

            switch (key)
            {
                case "disconnected":
                    break;

                case "apollo-off":
                    snap.Apollo.Running = false;
                    snap.Apollo.ServiceState = "Stopped";
                    break;

                case "instant-off":
                    snap.Apollo.InstantDisconnectConfigured = false;
                    break;

                case "sudovda-missing":
                    snap.Apollo.SudoVdaPresent = false;
                    snap.Apollo.SudoVdaErrorCode = -1;
                    break;

                case "usb-enc-warn":
                    snap.Apollo.LanEncryptionMode = 1;
                    snap.UsbNetwork = MakeHealthyUsb();
                    break;

                case "multi-adb":
                    adbEnabled = true;
                    snap.UsbNetwork = MakeHealthyUsb();
                    snap.Android = new AndroidDeviceStatus
                    {
                        AdbFound = true,
                        AdbPath = "adb.exe",
                        SelectionRequired = true,
                        AvailableDevices = new List<AdbDeviceEntry>
                        {
                            new AdbDeviceEntry { Serial = "SIM-DEVICE-01", State = "device", Model = "SimPhone A" },
                            new AdbDeviceEntry { Serial = "SIM-DEVICE-02", State = "device", Model = "SimTablet B" }
                        }
                    };
                    break;

                case "apipa":
                    snap.UsbNetwork = MakeHealthyUsb();
                    snap.UsbNetwork.IpAddress = "169.254.12.34";
                    snap.UsbNetwork.IPv4Mask = "255.255.0.0";
                    snap.UsbNetwork.IsApipa = true;
                    snap.UsbNetwork.HasDefaultGateway = false;
                    break;

                case "stalled-usb":
                    snap.UsbNetwork = MakeHealthyUsb();
                    snap.UsbNetwork.LinkSpeedBps = 0;
                    snap.UsbNetwork.IsLinkReachable = false;
                    break;

                case "subnet-mismatch-static":
                    adbEnabled = true;
                    snap.UsbNetwork = MakeHealthyUsb();
                    snap.UsbNetwork.IpAddress = "198.51.100.200";
                    snap.UsbNetwork.IsStaticIp = true;
                    snap.Android = MakeConnectedAndroid(false);
                    snap.Android.PhoneUsbIp = "192.0.2.10";
                    break;

                case "multi-usb":
                    snap.UsbNetwork = MakeHealthyUsb();
                    snap.UsbNetwork.MultipleAdaptersDetected = true;
                    snap.UsbNetwork.Candidates.Add(new UsbAdapterCandidate { Name = "Ethernet Sim 1", IpAddress = "192.0.2.100", IPv4Mask = "255.255.255.0", LinkSpeedBps = 425900000, IsLinkReachable = true });
                    snap.UsbNetwork.Candidates.Add(new UsbAdapterCandidate { Name = "Ethernet Sim 2", IpAddress = "198.51.100.100", IPv4Mask = "255.255.255.0", LinkSpeedBps = 425900000, IsLinkReachable = true });
                    break;

                case "ready-pair":
                    adbEnabled = true;
                    snap.UsbNetwork = MakeHealthyUsb();
                    snap.Android = MakeConnectedAndroid(false);
                    break;

                case "clone":
                    adbEnabled = true;
                    snap.UsbNetwork = MakeHealthyUsb();
                    snap.Android = MakeConnectedAndroid(true);
                    snap.Apollo = MakeHealthyApollo(true);
                    snap.Topology = DisplayTopology.Clone;
                    snap.HasApolloCcdTarget = true;
                    snap.IsApolloCloned = true;
                    snap.HasIndependentCcdSource = false;
                    break;

                case "extended":
                    adbEnabled = true;
                    snap.UsbNetwork = MakeHealthyUsb();
                    snap.Android = MakeConnectedAndroid(true);
                    snap.Apollo = MakeHealthyApollo(true);
                    snap.Topology = DisplayTopology.Extend;
                    snap.ApolloVirtualDisplay = MakeVirtual(1920, 150);
                    snap.HasApolloCcdTarget = true;
                    snap.HasIndependentCcdSource = true;
                    break;

                case "stale-vda":
                    snap.UsbNetwork = MakeHealthyUsb();
                    snap.Apollo = MakeHealthyApollo(false);
                    snap.Topology = DisplayTopology.Extend;
                    snap.ApolloVirtualDisplay = MakeVirtual(1920, 150);
                    snap.HasApolloCcdTarget = true;
                    snap.HasIndependentCcdSource = true;
                    break;

                case "dpi-low":
                    adbEnabled = true;
                    snap.UsbNetwork = MakeHealthyUsb();
                    snap.Android = MakeConnectedAndroid(true);
                    snap.Apollo = MakeHealthyApollo(true);
                    snap.Topology = DisplayTopology.Extend;
                    snap.ApolloVirtualDisplay = MakeVirtual(1920, 100);
                    snap.HasApolloCcdTarget = true;
                    snap.HasIndependentCcdSource = true;
                    break;

                case "vpn-active":
                    snap.UsbNetwork = MakeHealthyUsb();
                    snap.UsbNetwork.IsVpnActive = true;
                    snap.UsbNetwork.ActiveVpnName = "SimVPN";
                    break;

                case "thermal-high":
                    adbEnabled = true;
                    snap.UsbNetwork = MakeHealthyUsb();
                    snap.Android = MakeConnectedAndroid(true);
                    snap.Android.BatteryTempC = 42.5;
                    snap.Android.BrightnessPercent = 85;
                    snap.Apollo = MakeHealthyApollo(true);
                    snap.Topology = DisplayTopology.Extend;
                    snap.ApolloVirtualDisplay = MakeVirtual(1920, 150);
                    snap.HasApolloCcdTarget = true;
                    snap.HasIndependentCcdSource = true;
                    break;

                default:
                    return false;
            }

            snapshot = snap;
            return true;
        }
    }
}
