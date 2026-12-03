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
            : error == "needs-extras" ? "Needs Hands-free extras"
            : error == "network-not-allowed" ? "Allow wireless debugging on this Wi-Fi"
            : error == "not-authorised" ? "Connect the USB cable once to allow this PC"
            : error == "bluetooth-unavailable" ? "Bluetooth audio unavailable"
            : error == "busy" ? "Another scrcpy session is active"
            : null;
    }
}
