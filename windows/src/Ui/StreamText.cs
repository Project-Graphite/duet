namespace Duet
{
    static class StreamText
    {
        public static string Waiting(string reason) =>
            reason == "tap" ? "Tap the notification on your phone"
            : reason == "consent" ? "Allow it on your phone"
            : reason == "permission" ? "Allow audio recording on your phone"
            : "Connecting…";

        public static string Problem(string error) =>
            error == "declined" ? "Declined on the phone"
            : error == "timeout" ? "Not allowed in time"
            : error == "unavailable" ? "The phone can't share right now"
            : error == "needs-wifi" ? "Needs Wi-Fi"
            : error == "bluetooth-unavailable" ? "Bluetooth audio unavailable"
            : null;
    }
}