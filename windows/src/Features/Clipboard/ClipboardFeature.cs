using System;
using System.Collections.Generic;
using System.Text;

namespace Duet
{
    partial class Settings
    {
        public string ClipboardMode = "both";
        public bool? ClipboardSync;
    }

    sealed class ClipboardFeature : Feature
    {
        static readonly string[] Modes = { "off", "pcToPhone", "phoneToPc", "both" };

        string received;
        string sent;

        public ClipboardFeature(PhoneLink link) : base(link)
        {
            link.On("clipboard", message => OnClipboard(message.Str("text"), message.Bool("manual")));
            Mode = link.Share("clipboard.mode", value => value is string mode && Array.IndexOf(Modes, mode) >= 0, () => link.Settings.ClipboardMode, value =>
            {
                link.Settings.ClipboardMode = (string)value;
                link.Settings.Save();
                Notify();
            });
            link.Share("clipboard.sync", value => value is bool, () => link.Settings.ClipboardMode != "off", value => Mode.Set((bool)value ? "both" : "off"));
            Migrate(link.Settings);
            if (!Mode.Valid) link.Settings.ClipboardMode = "both";
            ClipboardText.Watch(() => Offer(ClipboardText.TryGetShareable, false));
            link.PasteRequested += () => Offer(ClipboardText.TryGetShareable, true);
        }

        public static void Migrate(Settings settings)
        {
            if (settings.ClipboardSync == null) return;
            settings.ClipboardMode = settings.ClipboardSync == true ? "both" : "off";
            settings.ClipboardSync = null;
            settings.Save();
        }

        public SharedSetting Mode { get; }

        public Func<string, bool> Place { get; set; } = ClipboardText.TrySet;

        bool PcSends => Link.Settings.ClipboardMode == "pcToPhone" || Link.Settings.ClipboardMode == "both";

        bool PhoneSends => Link.Settings.ClipboardMode == "phoneToPc" || Link.Settings.ClipboardMode == "both";

        public override string Title => "Clipboard";

        public override string Status => !Link.IsConnected ? null
            : Link.Settings.ClipboardMode == "both" ? "Both ways"
            : Link.Settings.ClipboardMode == "pcToPhone" ? "PC to phone"
            : Link.Settings.ClipboardMode == "phoneToPc" ? "Phone to PC"
            : "Off";

        public override IEnumerable<FeatureAction> TrayItems()
        {
            if (!Link.IsConnected) yield break;
            yield return new FeatureAction("Send clipboard now", SendClipboard);
        }

        public override System.Windows.FrameworkElement CreateView() => new ClipboardView(Link, this);

        static bool Fits(Dictionary<string, object> message) => Encoding.UTF8.GetByteCount(Json.Write(message)) < 1024 * 1024;

        public void Copied(string text) => Offer(() => text, false);

        public void Pasted(string text) => Offer(() => text, true);

        void Offer(Func<string> read, bool manual)
        {
            if (!Link.IsConnected || (!manual && !PcSends)) return;
            var text = read();
            if (string.IsNullOrEmpty(text) || (!manual && (text == received || text == sent))) return;
            var message = Message(text, manual);
            if (!Fits(message)) return;
            sent = text;
            Link.Send(message);
        }

        static Dictionary<string, object> Message(string text, bool manual)
        {
            var message = Json.Message("clipboard", "text", text);
            if (manual) message["manual"] = true;
            return message;
        }

        void OnClipboard(string text, bool manual)
        {
            if (string.IsNullOrEmpty(text) || (!manual && !PhoneSends)) return;
            received = text;
            if (!Place(text))
            {
                ShowToast("Could not copy from " + Link.Phone.Name, "Another app is holding the clipboard. Try again.");
                return;
            }
            if (manual && !PhoneSends) ShowToast("Copied from " + Link.Phone.Name, text.Length + (text.Length == 1 ? " character is" : " characters are") + " on the clipboard.");
        }

        public void SendClipboard()
        {
            if (!Link.IsConnected) return;
            var text = ClipboardText.TryGet();
            if (text == null)
            {
                ShowToast("Could not read the clipboard", "Another app is holding the clipboard. Try again.");
                return;
            }
            if (text.Length == 0)
            {
                ShowToast("Nothing to send", "The clipboard has no text.");
                return;
            }
            var message = Message(text, true);
            if (!Fits(message))
            {
                ShowToast("Too much text to send", "Save the text to a file and send the file instead.");
                return;
            }
            sent = text;
            Link.Send(message);
            ShowToast("Sent to " + Link.Phone.Name, "The clipboard text is on your phone.");
        }
    }
}
