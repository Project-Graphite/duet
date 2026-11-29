using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Media.Imaging;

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

        const int MaxPngBytes = (1024 * 1024 - 128) / 4 * 3;

        string received;
        string sent;
        string receivedImage;
        string sentImage;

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
            link.On("clipboardImage", message => OnClipboardImage(message.Str("png"), message.Bool("manual")));
            ClipboardText.Watch(() => OfferClipboard(false));
            link.PasteRequested += () => OfferClipboard(true);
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

        public Func<ClipImage, bool> PlaceImage { get; set; } = ClipboardImage.TrySet;

        bool PcSends => Link.Settings.ClipboardMode == "pcToPhone" || Link.Settings.ClipboardMode == "both";

        bool PhoneSends => Link.Settings.ClipboardMode == "phoneToPc" || Link.Settings.ClipboardMode == "both";

        public override string Title => "Clipboard";
        public override string Glyph => "Clipboard";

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

        public void CopiedImage(BitmapSource image) => OfferImage(image, false, null);

        public void PastedImage(BitmapSource image) => OfferImage(image, true, null);

        public void SendImage(BitmapSource image) => OfferImage(image, true, sent =>
        {
            if (sent) ReportDone("Sent to " + Link.Phone.Name, "The clipboard picture is on your phone.");
            else ReportError("Picture too large to send", "Even resized it doesn't fit. Save it to a file and send the file instead.");
        });

        void OfferClipboard(bool manual)
        {
            if (!Link.IsConnected || (!manual && !PcSends)) return;
            var text = ClipboardText.TryGetShareable();
            if (!string.IsNullOrEmpty(text)) Offer(() => text, manual);
            else OfferImage(ClipboardText.TryGetShareableImage(), manual, null);
        }

        void OfferImage(BitmapSource image, bool manual, Action<bool> finished)
        {
            if (image == null || !Link.IsConnected || (!manual && !PcSends)) return;
            if (Link.OverRelay)
            {
                if (manual) ReportError("Could not send the picture", LinkText.NeedsLocal);
                return;
            }
            Task.Run(() => ClipboardImage.Encode(image, MaxPngBytes)).ContinueWith(encoded => Link.OnUi(() =>
            {
                if (encoded.IsFaulted)
                {
                    Log.Write("clipboard image: " + Log.Describe(encoded.Exception));
                    return;
                }
                var clip = encoded.Result;
                if (!Link.IsConnected || Link.OverRelay) return;
                if (clip.Png == null)
                {
                    finished?.Invoke(false);
                    return;
                }
                if (!manual && (clip.Hash == receivedImage || clip.Hash == sentImage)) return;
                var message = Json.Message("clipboardImage", "png", Convert.ToBase64String(clip.Png));
                if (manual) message["manual"] = true;
                sentImage = clip.Hash;
                if (Link.Send(message)) finished?.Invoke(true);
            }));
        }

        void OnClipboardImage(string base64, bool manual)
        {
            if (Link.OverRelay || string.IsNullOrEmpty(base64) || base64.Length > 1024 * 1024 || (!manual && !PhoneSends)) return;
            Task.Run(() =>
            {
                var png = Convert.FromBase64String(base64);
                var image = ClipboardImage.Decode(png);
                return new ClipImage { Png = png, Hash = ClipboardImage.Hash(image), Image = image };
            }).ContinueWith(decoded => Link.OnUi(() =>
            {
                if (!Link.IsConnected || Link.OverRelay) return;
                if (decoded.IsFaulted)
                {
                    Log.Write("clipboard image from the phone: " + Log.Describe(decoded.Exception));
                    return;
                }
                receivedImage = decoded.Result.Hash;
                if (!PlaceImage(decoded.Result))
                {
                    ReportError("Could not copy from " + Link.Phone.Name, "Another app is holding the clipboard. Try again.");
                    return;
                }
                if (manual && !PhoneSends) ReportDone("Copied from " + Link.Phone.Name, "The picture is on the clipboard.");
            }));
        }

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
                ReportError("Could not copy from " + Link.Phone.Name, "Another app is holding the clipboard. Try again.");
                return;
            }
            if (manual && !PhoneSends) ReportDone("Copied from " + Link.Phone.Name, text.Length + (text.Length == 1 ? " character is" : " characters are") + " on the clipboard.");
        }

        public override FeatureAction Quick => new FeatureAction("Send clipboard now", SendClipboard);

        public void SendClipboard()
        {
            if (!Link.IsConnected) return;
            var text = ClipboardText.TryGet();
            if (text == null)
            {
                ReportError("Could not read the clipboard", "Another app is holding the clipboard. Try again.");
                return;
            }
            if (text.Length == 0)
            {
                var image = ClipboardImage.TryGet();
                if (image == null) ReportError("Nothing to send", "The clipboard has no text or picture.");
                else SendImage(image);
                return;
            }
            var message = Message(text, true);
            if (!Fits(message))
            {
                ReportError("Too much text to send", "Save the text to a file and send the file instead.");
                return;
            }
            sent = text;
            Link.Send(message);
            ReportDone("Sent to " + Link.Phone.Name, "The clipboard text is on your phone.");
        }
    }
}
