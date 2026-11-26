namespace Duet
{
    static class StreamText
    {
        public static string Waiting(string reason) =>
            reason == "tap" ? "Tap the Duet notification on your phone to start."
            : reason == "consent" ? "Allow sharing in the dialog on your phone."
            : reason == "permission" ? "Allow audio recording for Duet on your phone."
            : "Connecting to your phone…";

        public static string Problem(string error) =>
            error == "declined" ? "Sharing was declined on the phone. Try again and allow it."
            : error == "timeout" ? "Nobody allowed sharing on the phone in time. Try again."
            : error == "unavailable" ? "The phone can't share right now. Try again in a moment."
            : error == "needs-wifi" ? "Needs Wi-Fi. Connect your phone and this PC to the same network."
            : error == "bluetooth-unavailable" ? "Bluetooth audio isn't available. Open Audio for what to do."
            : null;
    }
}
