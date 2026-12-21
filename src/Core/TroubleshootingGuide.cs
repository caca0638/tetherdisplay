using System;

namespace TetherDisplay.Core
{
    public sealed class TroubleshootingTopic
    {
        public string TopicId { get; set; }
        public string Title { get; set; }
        public string LikelyIssue { get; set; }
        public string RecommendedAction { get; set; }
        public string[] Steps { get; set; }

        public TroubleshootingTopic()
        {
            TopicId = "no-usb";
            Title = "";
            LikelyIssue = "";
            RecommendedAction = "";
            Steps = new string[0];
        }
    }

    public static class TroubleshootingGuide
    {
        private static TroubleshootingTopic Make(string id)
        {
            string p = "trb_" + id.Replace('-', '_') + "_";
            return new TroubleshootingTopic
            {
                TopicId = id,
                Title = Strings.T(p + "title"),
                LikelyIssue = Strings.T(p + "issue"),
                RecommendedAction = Strings.T(p + "action"),
                Steps = new[]
                {
                    Strings.T(p + "s1"),
                    Strings.T(p + "s2"),
                    Strings.T(p + "s3")
                }
            };
        }

        public static TroubleshootingTopic Resolve(SystemSnapshot s, bool adbOn)
        {
            if (s == null) return Make("no-usb");

            var apollo = s.Apollo;
            var usb = s.UsbNetwork;
            var android = s.Android;

            if (apollo == null || !apollo.Installed || !apollo.Running)
                return Make("apollo-off");
            if (!apollo.InstantDisconnectConfigured)
                return Make("instant-off");
            if (!apollo.SudoVdaHealthy)
                return Make("sudovda-missing");
            if (apollo.IsUsbEncryptionIncompatible)
                return Make("usb-enc-warn");
            if (adbOn && android != null && android.SelectionRequired)
                return Make("multi-adb");
            if (usb != null && usb.Found && usb.MultipleAdaptersDetected)
                return Make("multi-usb");
            if (usb != null && usb.Found && usb.IsLinkStalled)
                return Make("stalled-usb");
            if (usb != null && usb.Found && usb.IsApipa)
                return Make("apipa");
            if (adbOn && s.IsSubnetMismatch)
                return (usb != null && usb.IsStaticIp) ? Make("subnet-mismatch-static") : Make("subnet-mismatch");
            if (usb == null || !usb.Found)
                return Make("no-usb");
            if (s.IsStaleVirtualDisplay)
                return Make("stale-vda");
            if (s.IsAndroidSessionActive && s.IsApolloCloned && !s.IsApolloExtended)
                return Make("clone-extend");
            if (s.IsAndroidSessionActive && s.ApolloVirtualDisplay != null && s.ApolloVirtualDisplay.DpiPercent <= 105)
                return Make("dpi-low");
            if (s.IsAndroidSessionActive)
                return Make("connected-ok");
            if (usb.IsVpnActive)
                return Make("vpn-active");

            return Make("ready-pair");
        }

        public static string BuildFirstConnectTip(DisplayPlacementSide side)
        {
            switch (side)
            {
                case DisplayPlacementSide.Left:
                    return Strings.T("first_tip_left");
                case DisplayPlacementSide.Top:
                    return Strings.T("first_tip_top");
                case DisplayPlacementSide.Bottom:
                    return Strings.T("first_tip_bottom");
                default:
                    return Strings.T("first_tip_right");
            }
        }
    }
}
