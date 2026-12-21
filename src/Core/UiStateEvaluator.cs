using System;
using System.Collections.Generic;
using System.Windows;

namespace TetherDisplay.Core
{
    public enum AlertKind
    {
        None = 0,
        PairingPin,
        ApolloOff,
        InstantDisconnectOff,
        SudoVdaUnhealthy,
        UsbEncryptionIncompatible,
        MultiAdbSelection,
        UsbLinkStalled,
        SubnetMismatchStatic,
        SubnetMismatchDhcp,
        StaleVirtualDisplay,
        LowDpi,
        VpnActive
    }

    public enum AlertActionKind
    {
        None = 0,
        OpenApolloPin,
        RunInstallRepair,
        Hide,
        ResetUsbLink,
        SwitchUsbToDhcp,
        OpenWindowsDisplaySettings
    }

    public sealed class AlertBannerDecision
    {
        public AlertKind Kind { get; set; }
        public AlertActionKind ActionKind { get; set; }
        public string Message { get; set; }
        public string ButtonText { get; set; }
        public bool IsVisible { get { return Kind != AlertKind.None; } }
    }

    public sealed class WizardDecision
    {
        public bool[] StepDone { get; set; }
        public int ActiveStepIndex { get; set; }
        public bool AllDone { get; set; }
        public string Message { get; set; }
        public bool ShowRepair { get; set; }
        public bool ShowDhcp { get; set; }
        public bool ShowResetUsb { get; set; }
        public bool ShowCopyIp { get; set; }
        public bool ShowPin { get; set; }
        public bool ShowExtend { get; set; }
        public bool ShowScale { get; set; }
        public bool HasAnyAction
        {
            get
            {
                return ShowRepair || ShowDhcp || ShowResetUsb || ShowCopyIp ||
                       ShowPin || ShowExtend || ShowScale;
            }
        }

        public WizardDecision()
        {
            StepDone = new bool[4];
            ActiveStepIndex = -1;
            Message = "";
        }
    }

    public static class UiStateEvaluator
    {
        public static bool HasWarningState(SystemSnapshot s, bool adbOn)
        {
            if (s == null) return false;
            bool staleVda = s.IsStaleVirtualDisplay;
            bool usbWarn = s.UsbNetwork != null && s.UsbNetwork.Found &&
                           (s.UsbNetwork.IsApipa || s.UsbNetwork.IsLinkStalled);
            bool apolloWarn = s.Apollo == null || !s.Apollo.Running ||
                              !s.Apollo.InstantDisconnectConfigured ||
                              !s.Apollo.SudoVdaHealthy ||
                              s.Apollo.IsUsbEncryptionIncompatible;
            return staleVda || s.IsSubnetMismatch || usbWarn || apolloWarn;
        }

        public static AlertBannerDecision EvaluateAlert(
            SystemSnapshot s,
            bool adbOn,
            string activePairingPin,
            DateTime pairingPinExpiresUtc,
            DateTime utcNow)
        {
            if (s == null) return new AlertBannerDecision { Kind = AlertKind.None, ActionKind = AlertActionKind.None };

            bool active = s.IsAndroidSessionActive;
            bool staleVda = s.IsStaleVirtualDisplay;
            var apollo = s.Apollo;
            var usb = s.UsbNetwork;
            var android = s.Android;

            if (!string.IsNullOrEmpty(activePairingPin) && utcNow < pairingPinExpiresUtc && !active)
            {
                return new AlertBannerDecision
                {
                    Kind = AlertKind.PairingPin,
                    ActionKind = AlertActionKind.OpenApolloPin,
                    Message = Strings.F("alert_pin_fmt", activePairingPin),
                    ButtonText = Strings.T("alert_pin_btn")
                };
            }
            if (apollo == null || !apollo.Installed || !apollo.Running)
            {
                return new AlertBannerDecision
                {
                    Kind = AlertKind.ApolloOff,
                    ActionKind = AlertActionKind.RunInstallRepair,
                    Message = Strings.T("alert_apollo_off"),
                    ButtonText = Strings.T("alert_apollo_btn")
                };
            }
            if (!apollo.InstantDisconnectConfigured)
            {
                return new AlertBannerDecision
                {
                    Kind = AlertKind.InstantDisconnectOff,
                    ActionKind = AlertActionKind.RunInstallRepair,
                    Message = Strings.T("alert_instant_off"),
                    ButtonText = Strings.T("alert_apply_btn")
                };
            }
            if (!apollo.SudoVdaHealthy)
            {
                return new AlertBannerDecision
                {
                    Kind = AlertKind.SudoVdaUnhealthy,
                    ActionKind = AlertActionKind.RunInstallRepair,
                    Message = Strings.T("alert_sudovda_missing"),
                    ButtonText = Strings.T("alert_apply_btn")
                };
            }
            if (apollo.Installed && apollo.IsUsbEncryptionIncompatible)
            {
                return new AlertBannerDecision
                {
                    Kind = AlertKind.UsbEncryptionIncompatible,
                    ActionKind = AlertActionKind.RunInstallRepair,
                    Message = Strings.T("alert_usb_enc_compat"),
                    ButtonText = Strings.T("btn_fix_usb_compat")
                };
            }
            if (adbOn && android != null && android.SelectionRequired)
            {
                return new AlertBannerDecision
                {
                    Kind = AlertKind.MultiAdbSelection,
                    ActionKind = AlertActionKind.Hide,
                    Message = Strings.T("alert_multi_adb"),
                    ButtonText = Strings.T("alert_hide_btn")
                };
            }
            if (usb != null && usb.Found && usb.IsLinkStalled)
            {
                return new AlertBannerDecision
                {
                    Kind = AlertKind.UsbLinkStalled,
                    ActionKind = AlertActionKind.ResetUsbLink,
                    Message = Strings.T("alert_link_stalled"),
                    ButtonText = Strings.T("btn_reset_usb")
                };
            }
            if (adbOn && s.IsSubnetMismatch)
            {
                string phoneIp = android != null ? android.PhoneUsbIp : "";
                string pcIp = usb != null ? usb.IpAddress : "";
                if (usb != null && usb.IsStaticIp)
                {
                    return new AlertBannerDecision
                    {
                        Kind = AlertKind.SubnetMismatchStatic,
                        ActionKind = AlertActionKind.SwitchUsbToDhcp,
                        Message = Strings.F("alert_subnet_static_fmt", phoneIp, pcIp),
                        ButtonText = Strings.T("btn_switch_dhcp")
                    };
                }
                return new AlertBannerDecision
                {
                    Kind = AlertKind.SubnetMismatchDhcp,
                    ActionKind = AlertActionKind.Hide,
                    Message = Strings.F("alert_subnet_fmt", phoneIp, pcIp),
                    ButtonText = Strings.T("alert_hide_btn")
                };
            }
            if (staleVda)
            {
                return new AlertBannerDecision
                {
                    Kind = AlertKind.StaleVirtualDisplay,
                    ActionKind = AlertActionKind.Hide,
                    Message = Strings.T("alert_stale_vda"),
                    ButtonText = Strings.T("alert_hide_btn")
                };
            }
            if (active && s.ApolloVirtualDisplay != null && s.ApolloVirtualDisplay.DpiPercent <= 105)
            {
                return new AlertBannerDecision
                {
                    Kind = AlertKind.LowDpi,
                    ActionKind = AlertActionKind.OpenWindowsDisplaySettings,
                    Message = Strings.T("alert_dpi"),
                    ButtonText = Strings.T("alert_dpi_btn")
                };
            }
            if (usb != null && usb.IsVpnActive)
            {
                return new AlertBannerDecision
                {
                    Kind = AlertKind.VpnActive,
                    ActionKind = AlertActionKind.Hide,
                    Message = Strings.F("alert_vpn_fmt", usb.ActiveVpnName),
                    ButtonText = Strings.T("alert_hide_btn")
                };
            }

            return new AlertBannerDecision { Kind = AlertKind.None, ActionKind = AlertActionKind.None };
        }

        public static WizardDecision EvaluateWizard(SystemSnapshot s)
        {
            var d = new WizardDecision();
            if (s == null) return d;

            bool step1Ok = ApolloController.IsStep1Ready(s.Apollo);
            bool step2Ok = ApolloController.IsStep2Ready(s.UsbNetwork, s.IsSubnetMismatch);
            bool step3Ok = step2Ok && s.IsAndroidSessionActive;
            var allPhysDisplays = new List<DisplayInfo>();
            if (s.PrimaryDisplay != null) allPhysDisplays.Add(s.PrimaryDisplay);
            if (s.ApolloVirtualDisplay != null) allPhysDisplays.Add(s.ApolloVirtualDisplay);
            if (s.OtherPhysicalDisplays != null) allPhysDisplays.AddRange(s.OtherPhysicalDisplays);
            bool step4Ok = step3Ok && s.IsApolloExtended &&
                           DisplayMonitor.IsApolloIndependentOfAllPhysical(allPhysDisplays) &&
                           s.HasIndependentCcdSource;
            bool allOk = step1Ok && step2Ok && step3Ok && step4Ok;

            d.StepDone = new[] { step1Ok, step2Ok, step3Ok, step4Ok };
            d.ActiveStepIndex = !step1Ok ? 0 : (!step2Ok ? 1 : (!step3Ok ? 2 : (!step4Ok ? 3 : -1)));
            d.AllDone = allOk;

            if (d.ActiveStepIndex == 0)
            {
                bool onlyVdaIssue = s.Apollo != null && s.Apollo.Installed && s.Apollo.Running &&
                                    s.Apollo.InstantDisconnectConfigured && !s.Apollo.SudoVdaHealthy;
                if (onlyVdaIssue)
                {
                    d.Message = s.Apollo.SudoVdaPresent
                        ? Strings.F("wiz_step1_vda_msg", s.Apollo.SudoVdaErrorCode)
                        : Strings.T("wiz_step1_vda_missing");
                }
                else
                {
                    d.Message = Strings.T("wiz_step1_msg");
                }
                d.ShowRepair = true;
            }
            else if (d.ActiveStepIndex == 1)
            {
                if (s.UsbNetwork != null && s.UsbNetwork.Found && s.UsbNetwork.IsLinkStalled)
                {
                    d.Message = Strings.T("wiz_step2_stalled");
                    d.ShowResetUsb = true;
                }
                else if (s.IsSubnetMismatch && s.UsbNetwork != null && s.Android != null &&
                         !string.IsNullOrEmpty(s.UsbNetwork.IpAddress) && !string.IsNullOrEmpty(s.Android.PhoneUsbIp))
                {
                    if (s.UsbNetwork.IsStaticIp)
                    {
                        d.Message = Strings.F("wiz_step2_mismatch_static", s.UsbNetwork.IpAddress, s.Android.PhoneUsbIp);
                        d.ShowDhcp = true;
                    }
                    else
                    {
                        d.Message = Strings.F("wiz_step2_mismatch", s.Android.PhoneUsbIp, s.UsbNetwork.IpAddress);
                    }
                }
                else
                {
                    d.Message = (s.UsbNetwork != null && s.UsbNetwork.MultipleAdaptersDetected)
                        ? Strings.T("wiz_step2_multi")
                        : Strings.T("wiz_step2_msg");
                }
            }
            else if (d.ActiveStepIndex == 2)
            {
                string ip = (s.UsbNetwork != null && !string.IsNullOrEmpty(s.UsbNetwork.IpAddress)) ? s.UsbNetwork.IpAddress : "";
                string profileName = (s.Apollo != null && !string.IsNullOrWhiteSpace(s.Apollo.VirtualProfileName))
                    ? s.Apollo.VirtualProfileName
                    : "TetherDisplay";
                d.Message = !string.IsNullOrEmpty(ip)
                    ? Strings.F("wiz_step3_fmt", ip, profileName)
                    : Strings.F("wiz_step3_wait", profileName);
                d.ShowCopyIp = !string.IsNullOrEmpty(ip) && !s.IsSubnetMismatch &&
                               (s.UsbNetwork == null || !s.UsbNetwork.IsLinkStalled);
                d.ShowPin = true;
            }
            else if (d.ActiveStepIndex == 3)
            {
                d.Message = Strings.T("wiz_step4_msg");
                d.ShowExtend = true;
                d.ShowScale = true;
            }
            else
            {
                d.Message = Strings.T("wiz_done");
                d.ShowScale = true;
            }

            return d;
        }

        public static Size ComputeInitialWindowSize(Rect workArea, double desiredWidth = 460, double desiredHeight = 820)
        {
            double maxW = workArea.Width > 0 ? workArea.Width : desiredWidth;
            double maxH = workArea.Height > 0 ? workArea.Height : desiredHeight;
            double marginW = maxW > 460 ? 32 : 0;
            double marginH = maxH > 540 ? 32 : 0;
            double targetW = Math.Min(desiredWidth, Math.Max(1, maxW - marginW));
            double targetH = Math.Min(desiredHeight, Math.Max(1, maxH - marginH));
            return new Size(Math.Round(targetW), Math.Round(targetH));
        }
    }
}
