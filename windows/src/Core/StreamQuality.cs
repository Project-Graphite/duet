using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Duet
{
    static class StreamQuality
    {
        public const int AwaySize = 1280;
        public const int AwayFps = 30;
        public const int AwayBitrate = 3000000;
        public static readonly Tuple<string, string>[] Choices = { Tuple.Create("Saver", "saver"), Tuple.Create("Balanced", "balanced"), Tuple.Create("High", "high") };

        public static readonly Tuple<string, object>[] FpsChoices = { Tuple.Create("Auto", (object)"auto"), Tuple.Create("30", (object)30), Tuple.Create("60", (object)60), Tuple.Create("90", (object)90), Tuple.Create("120", (object)120) };
        public static readonly Tuple<string, object>[] SizeChoices = { Tuple.Create("1280", (object)1280), Tuple.Create("1920", (object)1920), Tuple.Create("2560", (object)2560), Tuple.Create("Native", (object)"native") };
        static readonly Dictionary<string, int> BaseBitrates = new Dictionary<string, int> { ["1280"] = 4000000, ["1920"] = 8000000, ["2560"] = 14000000, ["native"] = 20000000 };

        public static bool AcceptsFps(object value) => FpsChoices.Any(choice => object.Equals(choice.Item2, value));
        public static bool AcceptsSize(object value) => SizeChoices.Any(choice => object.Equals(choice.Item2, value));

        public static object Stored(string value) => int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number.ToString(CultureInfo.InvariantCulture) == value ? (object)number : value;

        public static int Bitrate(string size, int fps, string quality, double displays = 1) => Math.Max(1000000, Math.Min(50000000, (int)(BaseBitrates[size] * Math.Max(0.5, fps / 60.0) * Scale[quality] * displays)));

        public static Dictionary<string, object> Fit(Dictionary<string, object> opening, RouteKind route)
        {
            var fitted = new Dictionary<string, object>(opening);
            var kind = fitted.Str("t");
            if (route != RouteKind.Away || kind != "screen" && kind != "camera") return fitted;
            fitted["fps"] = Math.Min(fitted.Int("fps") ?? AwayFps, AwayFps);
            fitted["bitrate"] = Math.Min(fitted.Int("bitrate") ?? AwayBitrate, AwayBitrate);
            if (kind == "screen") fitted["maxSize"] = Math.Min(fitted.Int("maxSize") ?? AwaySize, AwaySize);
            else if (fitted.Int("width", 1) is int width && fitted.Int("height", 1) is int height)
            {
                var scale = Math.Min(1.0, AwaySize / (double)Math.Max(width, height));
                fitted["width"] = Math.Max(2, (int)(width * scale) & ~1);
                fitted["height"] = Math.Max(2, (int)(height * scale) & ~1);
            }
            return fitted;
        }

        public static readonly Dictionary<string, double> Scale = new Dictionary<string, double> { ["saver"] = 0.5, ["balanced"] = 1, ["high"] = 2 };
    }
}
