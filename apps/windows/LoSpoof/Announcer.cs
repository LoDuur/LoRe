using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation.Peers;

namespace LoSpoof;

internal static class Announcer
{
    public static void Announce(UIElement source, string message)
    {
        var peer = FrameworkElementAutomationPeer.FromElement(source) ?? FrameworkElementAutomationPeer.CreatePeerForElement(source);
        peer?.RaiseNotificationEvent(
            AutomationNotificationKind.Other,
            AutomationNotificationProcessing.ImportantMostRecent,
            message,
            "LoSpoofAnnouncement");
    }
}
