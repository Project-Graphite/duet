using System;
using System.Collections.Generic;
using System.Text;

namespace Duet
{
    partial class Settings
    {
        public bool ClipboardSync = true;
    }

    sealed class ClipboardFeature : Feature
    {
        string received;
        string sent;

        public ClipboardFeature(PhoneLink link) : base(link)
        {
            link.On("clipboard", message => OnClipboard(message.Str("text")));
            Sync = link.Share("clipboard.sync", value => value is bool, () => link.Settings.ClipboardSync, value =>
            {
                link.Settings.ClipboardSync = (bool)value;
                link.Settings.Save();
                Notify();
            });
            ClipboardText.Watch(() => ShareQuietly(ClipboardText.TryGetShareable, false));
            link.PasteRequested += () => ShareQuietly(ClipboardText.TryGetShareable, true);
        }

        public SharedSetting Sync { get; }

        public override string Title => "Clipboard";
        public override string Status => !Link.IsConnected ? null : Link.Settings.ClipboardSync ? "In sync" : "Off";

        public override IEnumerable<FeatureAction> TrayItems()
        {
            if (!Link.IsConnected) yield break;
            yield return new FeatureAction("Send clipboard now", SendClipboard);
        }

        public override System.Windows.FrameworkElement CreateView() => new ClipboardView(Link, this);

        static bool Fits(Dictionary<string, object> message) => Encoding.UTF8.GetByteCount(Json.Write(message)) < 1024 * 1024;

        public void Copied(string text) => ShareQuietly(() => text, false);

        void ShareQuietly(Func<string> read, bool evenIfShared)
        {
            if (!Link.Settings.ClipboardSync || !Link.IsConnected) return;
            var text = read();
            if (string.IsNullOrEmpty(text) || (!evenIfShared && (text == received || text == sent))) return;
            var message = Json.Message("clipboard", "text", text);
            if (!Fits(message)) return;
            sent = text;
            Link.Send(message);
        }

        void OnClipboard(string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            received = text;
            if (!ClipboardText.TrySet(text))
            {
                ShowToast("Could not copy from " + Link.Phone.Name, "Another app is holding the clipboard. Try again.");
                return;
            }
            if (!Link.Settings.ClipboardSync) ShowToast("Copied from " + Link.Phone.Name, text.Length + (text.Length == 1 ? " character is" : " characters are") + " on the clipboard.");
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
            var message = Json.Message("clipboard", "text", text);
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
