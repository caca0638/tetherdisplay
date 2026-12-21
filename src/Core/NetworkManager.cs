using System;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace TetherDisplay.Core
{
    public static class NetworkManager
    {
        private static readonly Regex UsbIncludeRegex = new Regex(
            @"NDIS|NCM|RNDIS|USB.*Ethernet|Android|SAMSUNG|Xiaomi|HUAWEI|OnePlus|Google.*USB|Mobile.*Network",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex UsbExcludeRegex = new Regex(
            @"Realtek|Intel|ExpressVPN|TAP|TUN|WireGuard|Hyper-V|VMware|VirtualBox|Bluetooth|Loopback|ASIX|DisplayLink|Apple Mobile|Thunderbolt|Dock|AX88|RTL815|Surface Ethernet",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex VpnRegex = new Regex(
            @"VPN|TAP|TUN|WireGuard|Tailscale|ZeroTier",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        public static UsbNetworkStatus Inspect()
        {
            return Inspect(null, null);
        }

        public static bool IsSameSubnet(string localIp, string localMask, string phoneIp, int? phonePrefix)
        {
            IPAddress local, mask, phone;
            if (!IPAddress.TryParse(localIp, out local) || !IPAddress.TryParse(localMask, out mask) ||
                !IPAddress.TryParse(phoneIp, out phone) || local.AddressFamily != AddressFamily.InterNetwork ||
                mask.AddressFamily != AddressFamily.InterNetwork || phone.AddressFamily != AddressFamily.InterNetwork) return false;

            byte[] localBytes = local.GetAddressBytes();
            byte[] maskBytes = mask.GetAddressBytes();
            byte[] phoneBytes = phone.GetAddressBytes();
            for (int i = 0; i < localBytes.Length; i++)
            {
                int difference = localBytes[i] ^ phoneBytes[i];
                if ((difference & maskBytes[i]) != 0) return false;
                if (phonePrefix.HasValue)
                {
                    int bits = Math.Max(0, Math.Min(8, phonePrefix.Value - i * 8));
                    if ((difference >> (8 - bits)) != 0) return false;
                }
            }
            return true;
        }

        public static bool ProbeLocalUsbReachability(string localIp, string localMask, string targetIp, int timeoutMs = 300)
        {
            if (string.IsNullOrWhiteSpace(localIp) || string.IsNullOrWhiteSpace(localMask) || string.IsNullOrWhiteSpace(targetIp))
                return false;
            if (!IsSameSubnet(localIp, localMask, targetIp, null))
                return false;
            try
            {
                using (var ping = new Ping())
                {
                    var reply = ping.Send(targetIp, timeoutMs);
                    return reply != null && reply.Status == IPStatus.Success;
                }
            }
            catch
            {
                return false;
            }
        }

        // Returns >0 for explicit metric, 0 for automatic metric, or null if the registry key could not be read.
        public static int? ReadIpv4InterfaceMetric(string interfaceGuid)
        {
            if (string.IsNullOrWhiteSpace(interfaceGuid)) return null;
            try
            {
                string keyPath = @"SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces\" + interfaceGuid.Trim();
                using (var key = Registry.LocalMachine.OpenSubKey(keyPath, false))
                {
                    if (key == null) return null;
                    object raw = key.GetValue("InterfaceMetric");
                    if (raw == null) return 0;
                    int metric;
                    if (int.TryParse(raw.ToString(), out metric) && metric >= 0) return metric;
                }
            }
            catch { }
            return null;
        }

        public static UsbNetworkStatus Inspect(string phoneIp, int? phonePrefix)
        {
            var status = new UsbNetworkStatus();
            try
            {
                NetworkInterface[] all = NetworkInterface.GetAllNetworkInterfaces();

                foreach (var ni in all)
                {
                    try
                    {
                        if (ni.OperationalStatus != OperationalStatus.Up) continue;

                        string desc = ni.Description ?? "";
                        string name = ni.Name ?? "";

                        if (ni.NetworkInterfaceType == NetworkInterfaceType.Wireless80211 ||
                            name.IndexOf("Wi-Fi", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            status.IsWifiConnected = true;
                        }

                        if (VpnRegex.IsMatch(desc) || VpnRegex.IsMatch(name))
                        {
                            status.IsVpnActive = true;
                            status.ActiveVpnName = desc;
                        }

                        if (UsbIncludeRegex.IsMatch(desc) && !UsbExcludeRegex.IsMatch(desc))
                        {
                            var cand = new UsbAdapterCandidate
                            {
                                Name = name,
                                Description = desc
                            };
                            try { cand.LinkSpeedBps = ni.Speed; }
                            catch { cand.LinkSpeedBps = -1; }

                            var ipProps = ni.GetIPProperties();
                            if (ipProps != null)
                            {
                                IPv4InterfaceProperties ipv4Props = null;
                                try { ipv4Props = ipProps.GetIPv4Properties(); }
                                catch (NetworkInformationException ex) { status.LastError = ex.Message; }
                                cand.IsStaticIp = (ipv4Props != null && !ipv4Props.IsDhcpEnabled);
                                string gatewayIp = null;
                                if (ipProps.GatewayAddresses != null)
                                {
                                    var gw = ipProps.GatewayAddresses.FirstOrDefault(g =>
                                        g.Address.AddressFamily == AddressFamily.InterNetwork &&
                                        !g.Address.ToString().Equals("0.0.0.0"));
                                    if (gw != null)
                                    {
                                        gatewayIp = gw.Address.ToString();
                                        cand.HasDefaultGateway = true;
                                    }
                                }
                                cand.InterfaceMetric = ReadIpv4InterfaceMetric(ni.Id);

                                if (ipProps.UnicastAddresses != null)
                                {
                                    var v4 = ipProps.UnicastAddresses
                                        .Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork)
                                        .Where(a => !IPAddress.IsLoopback(a.Address))
                                        .OrderByDescending(a => IsSameSubnet(a.Address.ToString(), a.IPv4Mask.ToString(), phoneIp, phonePrefix))
                                        .ThenBy(a => a.Address.ToString().StartsWith("169.254."))
                                        .FirstOrDefault();

                                    if (v4 != null)
                                    {
                                        cand.IpAddress = v4.Address.ToString();
                                        cand.IPv4Mask = v4.IPv4Mask.ToString();
                                        cand.IsApipa = cand.IpAddress.StartsWith("169.254.");
                                    }
                                }

                                if (cand.LinkSpeedBps == 0 && !cand.IsApipa && !string.IsNullOrEmpty(cand.IpAddress))
                                {
                                    string probeTarget = null;
                                    if (!string.IsNullOrWhiteSpace(phoneIp) && IsSameSubnet(cand.IpAddress, cand.IPv4Mask, phoneIp, phonePrefix))
                                        probeTarget = phoneIp;
                                    else if (!string.IsNullOrWhiteSpace(gatewayIp) && IsSameSubnet(cand.IpAddress, cand.IPv4Mask, gatewayIp, null))
                                        probeTarget = gatewayIp;

                                    if (!string.IsNullOrEmpty(probeTarget))
                                        cand.IsLinkReachable = ProbeLocalUsbReachability(cand.IpAddress, cand.IPv4Mask, probeTarget, 300);
                                }
                            }

                            status.Candidates.Add(cand);
                        }
                    }
                    catch (Exception ex)
                    {
                        status.LastError = ni.Name + ": " + ex.Message;
                    }
                }

                UsbAdapterCandidate selected = null;
                if (status.Candidates.Count == 1)
                {
                    selected = status.Candidates[0];
                }
                else if (status.Candidates.Count > 1)
                {
                    if (!string.IsNullOrWhiteSpace(phoneIp))
                    {
                        var bySubnet = status.Candidates
                            .Where(c => !c.IsApipa && IsSameSubnet(c.IpAddress, c.IPv4Mask, phoneIp, phonePrefix))
                            .ToList();
                        if (bySubnet.Count == 1)
                        {
                            selected = bySubnet[0];
                        }
                    }

                    if (selected == null)
                    {
                        status.MultipleAdaptersDetected = true;
                    }
                }

                if (selected != null)
                {
                    status.Found = true;
                    status.AdapterName = selected.Name;
                    status.Description = selected.Description;
                    status.IpAddress = selected.IpAddress;
                    status.IPv4Mask = selected.IPv4Mask;
                    status.IsApipa = selected.IsApipa;
                    status.IsStaticIp = selected.IsStaticIp;
                    status.HasDefaultGateway = selected.HasDefaultGateway;
                    status.InterfaceMetric = selected.InterfaceMetric;
                    status.LinkSpeedBps = selected.LinkSpeedBps;
                    status.IsLinkReachable = selected.IsLinkReachable;
                }
            }
            catch (Exception ex)
            {
                status.LastError = ex.Message;
            }
            return status;
        }
    }
}
