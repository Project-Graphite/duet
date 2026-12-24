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

    sealed class Clip
    {
        public string Text;
        public bool IsPrivate;
        public bool FromPhone;
        public DateTime Time = DateTime.Now;
    }

    sealed class ClipboardFeature : Feature
    {
        static readonly string[] Modes = { "off", "pcToPhone", "phoneToPc", "both" };

        const int MaxPngBytes = (1024 * 1024 - 128) / 4 * 3;
        const int MostRecent = 10;

        (string content, bool isPrivate) received;
        (string content, bool isPrivate) sent;
        (string content, bool isPrivate) receivedImage;
        (string content, bool isPrivate) sentImage;

        public ClipboardFeature(PhoneLink link) : base(link)
        {
            link.On("clipboard", message => OnClipboard(message.Str("text"), message.Bool("manual"), message.Bool("private")));
            Mode = link.Share("clipboard.mode", value => value is string mode && Array.IndexOf(Modes, mode) >= 0, () => link.Settings.ClipboardMode, value =>
            {
                link.Settings.ClipboardMode = (string)value;
                link.Settings.Save();
                Notify();
            });
            link.Share("clipboard.sync", value => value is bool, () => link.Settings.ClipboardMode != "off", value => Mode.Set((bool)value ? "both" : "off"));
            Migrate(link.Settings);
            if (!Mode.Valid) link.Settings.ClipboardMode = "both";
            link.On("clipboardImage", message => OnClipboardImage(message.Str("png"), message.Bool("manual"), message.Bool("private")));
            ClipboardText.Watch(() => OfferClipboard(false));
            link.PasteRequested += () => OfferClipboard(true);
            link.Forgotten += () =>
            {
                Latest = null;
                Recent.Clear();
            };
        }

        public static void Migrate(Settings settings)
        {
            if (settings.ClipboardSync == null) return;
            settings.ClipboardMode = settings.ClipboardSync == true ? "both" : "off";
            settings.ClipboardSync = null;
            settings.Save();
        }

        public SharedSetting Mode { get; }

        public Clip Latest { get; private set; }

        public List<Clip> Recent { get; } = new List<Clip>();

        public Func<string, bool, bool> Place { get; set; } = (text, isPrivate) => ClipboardText.TrySet(text, isPrivate, 1);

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
            yield return new FeatureAction("Send clipboard", SendClipboard);
        }

        public override System.Windows.FrameworkElement CreateView() => new ClipboardView(Link, this);

        void Keep(string text, bool isPrivate, bool fromPhone)
        {
            Latest = new Clip { Text = isPrivate ? null : text, IsPrivate = isPrivate, FromPhone = fromPhone };
            if (Latest.Text != null)
            {
                Recent.RemoveAll(clip => clip.Text == text);
                Recent.Insert(0, Latest);
                if (Recent.Count > MostRecent) Recent.RemoveAt(MostRecent);
            }
            Notify();
        }

        public void ClearRecent()
        {
            Latest = null;
            Recent.Clear();
            Notify();
        }

        public void Copy(Clip clip)
        {
            Link.Retry(() => Place(clip.Text, false), placed =>
            {
                if (placed) ReportDone("Copied", "The text is on the clipboard.");
                else ReportError("Could not copy it", "Another app is holding the clipboard. Try again.");
            });
        }

        static bool Fits(Dictionary<string, object> message) => message.Str("text").Length * 6 < 1024 * 1024 - 256 || Encoding.UTF8.GetByteCount(Json.Write(message)) < 1024 * 1024;

        public void Copied(string text, bool isPrivate = false) => Offer(text, false, isPrivate);

        public void Pasted(string text, bool isPrivate = false) => Offer(text, true, isPrivate);

        public void CopiedImage(BitmapSource image, bool isPrivate = false) => OfferImage(image, false, isPrivate, null);

        public void PastedImage(BitmapSource image, bool isPrivate = false) => OfferImage(image, true, isPrivate, null);

        public void SendImage(BitmapSource image, bool isPrivate = false) => OfferImage(image, true, isPrivate, sent =>
        {
            if (sent) ReportDone("Sent to " + Link.Phone.Name, isPrivate ? "Copied to the clipboard." : "The clipboard picture is on your phone.");
            else ReportError("Picture too large to send", "Even resized it doesn't fit. Save it to a file and send the file instead.");
        });

        void Read(Action<(string text, BitmapSource image, bool isPrivate)?> done) =>
            Task.Run(() => ClipboardText.TryGet(out var text, out var image, out var isPrivate) ? (text, image, isPrivate) : ((string, BitmapSource, bool)?)null)
                .ContinueWith(read => Link.OnUi(() => done(read.Result)));

        void OfferClipboard(bool manual)
        {
            if (!Included || !Link.IsConnected || (!manual && !PcSends)) return;
            Read(clipboard =>
            {
                if (clipboard == null) return;
                if (clipboard.Value.text.Length != 0) Offer(clipboard.Value.text, manual, clipboard.Value.isPrivate);
                else OfferImage(clipboard.Value.image, manual, clipboard.Value.isPrivate, null);
            });
        }

        void OfferImage(BitmapSource image, bool manual, bool isPrivate, Action<bool> finished)
        {
            if (image == null || !Link.IsConnected || (!manual && (!PcSends || Link.SavingData))) return;
            Task.Run(() => ClipboardImage.Encode(image, MaxPngBytes)).ContinueWith(encoded => Link.OnUi(() =>
            {
                if (encoded.IsFaulted)
                {
                    Log.Write("clipboard image: " + Log.Describe(encoded.Exception));
                    return;
                }
                var clip = encoded.Result;
                if (!Link.IsConnected) return;
                if (clip.Png == null)
                {
                    finished?.Invoke(false);
                    return;
                }
                if (!manual && (receivedImage.Equals((clip.Hash, isPrivate)) || sentImage.Equals((clip.Hash, isPrivate)))) return;
                var message = Message("clipboardImage", "png", Convert.ToBase64String(clip.Png), manual, isPrivate);
                sentImage = (clip.Hash, isPrivate);
                if (!Link.Send(message)) return;
                Keep(null, isPrivate, false);
                finished?.Invoke(true);
            }));
        }

        void OnClipboardImage(string base64, bool manual, bool isPrivate)
        {
            if (string.IsNullOrEmpty(base64) || base64.Length > 1024 * 1024 || (!manual && !PhoneSends)) return;
            Task.Run(() =>
            {
                var png = Convert.FromBase64String(base64);
                var image = ClipboardImage.Decode(png);
                return new ClipImage { Png = png, Hash = ClipboardImage.Hash(image), Image = image, IsPrivate = isPrivate };
            }).ContinueWith(decoded => Link.OnUi(() =>
            {
                if (!Link.IsConnected) return;
                if (decoded.IsFaulted)
                {
                    Log.Write("clipboard image from the phone: " + Log.Describe(decoded.Exception));
                    return;
                }
                receivedImage = (decoded.Result.Hash, isPrivate);
                Link.Retry(() => PlaceImage(decoded.Result), placed =>
                {
                    if (placed) Keep(null, isPrivate, true);
                    if (!placed) ReportError("Could not copy from " + Link.Phone.Name, "Another app is holding the clipboard. Try again.");
                    else if (manual && !PhoneSends) ReportDone("Copied from " + Link.Phone.Name, isPrivate ? "Copied to the clipboard." : "The picture is on the clipboard.");
                });
            }));
        }

        void Offer(string text, bool manual, bool isPrivate)
        {
            if (!Link.IsConnected || (!manual && !PcSends)) return;
            if (string.IsNullOrEmpty(text) || (!manual && (received.Equals((text, isPrivate)) || sent.Equals((text, isPrivate))))) return;
            var message = Message("clipboard", "text", text, manual, isPrivate);
            if (!Fits(message)) return;
            sent = (text, isPrivate);
            if (Link.Send(message)) Keep(text, isPrivate, false);
        }

        static Dictionary<string, object> Message(string type, string key, string value, bool manual, bool isPrivate)
        {
            var message = Json.Message(type, key, value);
            if (manual) message["manual"] = true;
            if (isPrivate) message["private"] = true;
            return message;
        }

        void OnClipboard(string text, bool manual, bool isPrivate)
        {
            if (string.IsNullOrEmpty(text) || (!manual && !PhoneSends)) return;
            received = (text, isPrivate);
            Link.Retry(() => Place(text, isPrivate), placed =>
            {
                if (placed) Keep(text, isPrivate, true);
                if (!placed) ReportError("Could not copy from " + Link.Phone.Name, "Another app is holding the clipboard. Try again.");
                else if (manual && !PhoneSends) ReportDone("Copied from " + Link.Phone.Name, isPrivate ? "Copied to the clipboard." : text.Length + (text.Length == 1 ? " character is" : " characters are") + " on the clipboard.");
            });
        }

        public override FeatureAction Quick => new FeatureAction("Send clipboard", SendClipboard);

        public void SendClipboard()
        {
            if (!Link.IsConnected) return;
            Read(clipboard =>
            {
                if (clipboard == null)
                {
                    ReportError("Could not read the clipboard", "Another app is holding the clipboard. Try again.");
                    return;
                }
                var (text, image, isPrivate) = clipboard.Value;
                if (text.Length == 0)
                {
                    if (image == null) ReportError("Nothing to send", "The clipboard has no text or picture.");
                    else SendImage(image, isPrivate);
                    return;
                }
                var message = Message("clipboard", "text", text, true, isPrivate);
                if (!Fits(message))
                {
                    ReportError("Too much text to send", "Save the text to a file and send the file instead.");
                    return;
                }
                sent = (text, isPrivate);
                Link.Send(message);
                Keep(text, isPrivate, false);
                ReportDone("Sent to " + Link.Phone.Name, isPrivate ? "Copied to the clipboard." : "The clipboard text is on your phone.");
            });
        }
    }
}
