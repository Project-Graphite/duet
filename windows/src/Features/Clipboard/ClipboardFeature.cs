using System.Collections.Generic;
using System.Text;

namespace Duet
{
    sealed class ClipboardFeature : Feature
    {
        public ClipboardFeature(PhoneLink link) : base(link)
        {
            link.On("clipboard", message => OnClipboard(message.Str("text")));
        }

        public override string Title => "Clipboard";
        public override string Status => Link.IsConnected ? "Send the text you copied on this PC to your phone. Text copied on the phone arrives here by itself." : null;

        public override IEnumerable<FeatureAction> TrayItems()
        {
            if (!Link.IsConnected) yield break;
            yield return new FeatureAction("Send clipboard", SendClipboard);
        }

        void OnClipboard(string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            if (!ClipboardText.TrySet(text))
            {
                ShowToast("Could not copy from " + Link.Phone.Name, "Another app is holding the clipboard. Try again.");
                return;
            }
            ShowToast("Copied from " + Link.Phone.Name, text.Length + (text.Length == 1 ? " character is" : " characters are") + " on the clipboard.");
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
            if (Encoding.UTF8.GetByteCount(Json.Write(message)) >= 1024 * 1024)
            {
                ShowToast("Too much text to send", "Save the text to a file and send the file instead.");
                return;
            }
            Link.Send(message);
            ShowToast("Sent to " + Link.Phone.Name, "The clipboard text is on your phone.");
        }
    }
}
