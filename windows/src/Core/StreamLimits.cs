using System;
using System.Collections.Generic;

namespace Duet
{
    sealed class StreamLimits
    {
        public static readonly StreamLimits Local = new StreamLimits(3840, 120, 50000000);
        public static readonly StreamLimits Away = new StreamLimits(1280, 30, 3000000);
        public static readonly StreamLimits Saving = new StreamLimits(960, 20, 1000000);

        public readonly int Size;
        public readonly int Fps;
        public readonly int Bitrate;

        StreamLimits(int size, int fps, int bitrate)
        {
            Size = size;
            Fps = fps;
            Bitrate = bitrate;
        }

        public Dictionary<string, object> Fit(Dictionary<string, object> opening)
        {
            var fitted = new Dictionary<string, object>(opening);
            var kind = fitted.Str("t");
            if (this == Local || kind != "screen" && kind != "camera") return fitted;
            fitted["fps"] = Math.Min(fitted.Int("fps") ?? Fps, Fps);
            fitted["bitrate"] = Math.Min(fitted.Int("bitrate") ?? Bitrate, Bitrate);
            if (kind == "screen") fitted["maxSize"] = Math.Min(fitted.Int("maxSize") ?? Size, Size);
            else if (fitted.Int("width", 1) is int width && fitted.Int("height", 1) is int height)
            {
                var scale = Math.Min(1.0, Size / (double)Math.Max(width, height));
                fitted["width"] = Math.Max(2, (int)(width * scale) & ~1);
                fitted["height"] = Math.Max(2, (int)(height * scale) & ~1);
            }
            return fitted;
        }
    }
}
