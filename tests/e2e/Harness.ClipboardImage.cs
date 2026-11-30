using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Duet.E2E
{
    sealed partial class Harness
    {
        static BitmapSource Picture(int width, int height, int seed, bool noise)
        {
            var random = new Random(seed);
            var pixels = new byte[width * height * 4];
            for (var index = 0; index < pixels.Length; index += 4)
            {
                var x = index / 4 % width;
                var y = index / 4 / width;
                pixels[index] = noise ? (byte)random.Next(256) : (byte)(x + seed);
                pixels[index + 1] = noise ? (byte)random.Next(256) : (byte)(y + seed * 3);
                pixels[index + 2] = noise ? (byte)random.Next(256) : (byte)seed;
                pixels[index + 3] = 255;
            }
            var image = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, pixels, width * 4);
            image.Freeze();
            return image;
        }

        static string PictureBase64(int seed) => Convert.ToBase64String(ClipboardImage.Encode(Picture(24, 24, seed, false), int.MaxValue).Png);

        async Task FakeClipboardImage()
        {
            var clipboard = Of<ClipboardFeature>();
            var placed = new List<ClipImage>();
            var place = clipboard.PlaceImage;
            clipboard.PlaceImage = clip =>
            {
                placed.Add(clip);
                return true;
            };
            try
            {
                var modes = new[] { "off", "pcToPhone", "phoneToPc", "both" };
                for (var index = 0; index < modes.Length; index++)
                {
                    var mode = modes[index];
                    fakeSession.Write(Json.Message("setSetting", "id", "clipboard.mode", "value", mode));
                    await PcSettings("clipboard.mode " + mode, changed => changed.Str("clipboard.mode") == mode);

                    var automatic = PictureBase64(10 + index);
                    var manual = PictureBase64(20 + index);
                    fakeSession.Write(Json.Message("clipboardImage", "png", automatic, "private", true));
                    fakeSession.Write(Json.Message("clipboardImage", "png", manual, "manual", true, "private", true));
                    await Until("the phone's manual private picture in " + mode, () => placed.Any(clip => clip.IsPrivate && Convert.ToBase64String(clip.Png) == manual), 5);
                    await Task.Delay(500);
                    Expect(placed.Any(clip => Convert.ToBase64String(clip.Png) == automatic) == (mode == "phoneToPc" || mode == "both"), "an automatic picture from the phone placed only when the mode includes phone to PC, in " + mode);
                    Expect(placed.Where(clip => Convert.ToBase64String(clip.Png) == automatic).All(clip => clip.IsPrivate), "an automatic private picture is marked when placed, in " + mode);

                    clipboard.CopiedImage(Picture(40, 30, 30 + index, false), isPrivate: true);
                    clipboard.PastedImage(Picture(41, 31, 40 + index, false), isPrivate: true);
                    var sends = mode == "pcToPhone" || mode == "both";
                    var pictures = new List<Dictionary<string, object>> { await PcSent("a clipboardImage in " + mode, m => m.Str("t") == "clipboardImage") };
                    if (sends) pictures.Add(await PcSent("the second clipboardImage in " + mode, m => m.Str("t") == "clipboardImage"));
                    var widths = pictures.Where(picture => picture.Bool("manual")).Select(picture => ClipboardImage.Decode(Convert.FromBase64String(picture.Str("png"))).PixelWidth).ToList();
                    Expect(widths.Count == 1 && widths[0] == 41, "the manual pasted picture sent in " + mode);
                    Expect(pictures.Count(picture => !picture.Bool("manual") && ClipboardImage.Decode(Convert.FromBase64String(picture.Str("png"))).PixelWidth == 40) == (sends ? 1 : 0), "a copied picture sent automatically only when the mode includes PC to phone, in " + mode);
                    Expect(pictures.All(picture => picture.Bool("private")), "manual and automatic private pictures carry the flag, in " + mode);
                }

                fakeSession.Write(Json.Message("setSetting", "id", "clipboard.mode", "value", "both"));
                await PcSettings("clipboard.mode both", changed => changed.Str("clipboard.mode") == "both");
                var received = PictureBase64(60);
                fakeSession.Write(Json.Message("clipboardImage", "png", received));
                await Until("the picture to land", () => placed.Any(clip => !clip.IsPrivate && Convert.ToBase64String(clip.Png) == received), 5);
                clipboard.CopiedImage(ClipboardImage.Decode(Convert.FromBase64String(received)));
                await PcSendsNo("clipboardImage", 800);
                clipboard.PastedImage(ClipboardImage.Decode(Convert.FromBase64String(received)));
                Expect((await PcSent("the same picture pasted by hand", m => m.Str("t") == "clipboardImage")).Bool("manual"), "a manual send of a picture that was just received");
                var logFile = System.IO.Path.Combine(Log.LogsDir, "duet.log");
                Expect(!System.IO.File.Exists(logFile) || !System.IO.File.ReadAllText(logFile).Contains("clipboard image: "), "no encoding failure in the log");

                fakeSession.Write(Json.Message("clipboardImage", "png", "this is not base64"));
                fakeSession.Write(Json.Message("clipboardImage", "png", Convert.ToBase64String(new byte[] { 1, 2, 3 })));
                var after = PictureBase64(61);
                fakeSession.Write(Json.Message("clipboardImage", "png", after));
                await Until("a good picture after bad ones", () => placed.Any(clip => Convert.ToBase64String(clip.Png) == after), 5);

                var big = Picture(1200, 900, 5, true);
                Expect(ClipboardImage.Encode(big, int.MaxValue).Png.Length > 1024 * 1024, "the test picture to be larger than 1 MiB as a PNG");
                PopupsOn(PopupKind.Errors);
                var mark = toasts.Count;
                clipboard.SendImage(big);
                var sent = await PcSent("the resized big picture", m => m.Str("t") == "clipboardImage");
                Expect(!sent.ContainsKey("private"), "a regular picture has no privacy flag");
                var png2 = Convert.FromBase64String(sent.Str("png"));
                var decoded = ClipboardImage.Decode(png2);
                Expect(sent.Bool("manual") && Json.Write(sent).Length < 1024 * 1024 && png2.Length <= 1024 * 1024 && decoded.PixelWidth < 1200 && Math.Abs(decoded.PixelWidth * 900.0 / 1200 - decoded.PixelHeight) < 2,
                    "a manual big picture resized to fit 1 MiB with its aspect ratio, got " + decoded.PixelWidth + "x" + decoded.PixelHeight + " in " + png2.Length + " bytes");
                await Toasted("Sent to", mark, 5);
            }
            finally
            {
                clipboard.PlaceImage = place;
                clipboard.Mode.Set("off");
            }
        }
    }
}
