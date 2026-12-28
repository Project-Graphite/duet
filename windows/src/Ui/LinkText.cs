namespace Duet
{
    static class LinkText
    {
        public const string NeedsLocal = "Same network required";
        public const string LocalBlocked = "To connect over Wi-Fi, allow local network (LAN) traffic in your VPN or firewall on this PC.";

        public static string State(PhoneLink link) =>
            link.Phone == null ? (link.State == LinkState.Pairing ? "Pairing…" : "No phone paired")
            : link.Switching ? "Switching networks…"
            : link.State == LinkState.Connected ? "Connected · " + (link.OverAway ? "Away" : link.OverBluetooth ? "Bluetooth" : "Wi-Fi")
            : link.State == LinkState.Pairing ? "Pairing…"
            : link.PhoneReinstalled ? "Reinstalled on the phone"
            : link.State == LinkState.Disconnected ? (link.DisconnectedHere == true ? "Disconnected on this PC" : link.DisconnectedHere == false ? "Disconnected on the phone" : "Disconnected")
            : link.Failure != null ? "Connection failed"
            : link.HadSession ? "Reconnecting…"
            : link.State == LinkState.Connecting ? "Connecting…"
            : "Looking for your phone";

        public static string Tone(PhoneLink link) =>
            link.State == LinkState.Connected && !link.Switching ? "Positive"
            : link.Phone != null && (link.PhoneReinstalled || link.Failure != null) && link.State != LinkState.Pairing ? "Danger"
            : link.Phone == null || link.State == LinkState.Disconnected ? "TextMuted"
            : "Warning";

        public static string Detail(PhoneLink link)
        {
            var name = link.Phone?.Name ?? "your phone";
            return link.State == LinkState.Connected ? (link.OverAway ? link.LocalBlocked ? LocalBlocked : (link.Route.Relay == null ? "Directly over the internet." : "Through " + link.Route.Relay + ".") + (link.SavingData ? " Saving mobile data." : " May use mobile data.") : link.OverBluetooth ? "Some features need Wi-Fi." : null)
                : link.PhoneReinstalled ? "Duet on " + name + " was reinstalled or reset, so it no longer knows this PC."
                : link.State == LinkState.Disconnected ? (link.DisconnectedHere == null && link.Settings.Away ? "When away, select Connect on both devices." : "Connect again here or on the phone.")
                : link.LocalBlocked ? LocalBlocked
                : link.Failure == "refused" ? name + " refused the connection. Open Duet on it."
                : link.Failure == "wrong-pairing" ? name + " has different pairing details. Pair it again."
                : link.Failure == "no-answer" ? name + " didn't respond. Connect both devices to the same network."
                : "Open Duet on " + name + ".";
        }
    }
}
