using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;

namespace Duet
{
    interface IMediaKeySink
    {
        void Press(ushort key);
    }

    interface ILinkOpener
    {
        void Open(string url);
    }

    sealed class PcRemoteFeature : Feature
    {
        const int MaxKeysPerSecond = 10;
        const int MaxUrlLength = 2048;

        static readonly Dictionary<string, ushort> MediaKeys = new Dictionary<string, ushort>
        {
            ["playPause"] = 0xB3, ["next"] = 0xB0, ["previous"] = 0xB1,
            ["volumeUp"] = 0xAF, ["volumeDown"] = 0xAE, ["mute"] = 0xAD
        };

        readonly ILinkOpener opener;
        readonly Queue<long> pressed = new Queue<long>();
        readonly object gate = new object();
        long lastOpen;

        public PcRemoteFeature(PhoneLink link, IMediaKeySink keys, ILinkOpener opener) : base(link)
        {
            this.opener = opener;
            link.On("pcMediaKey", message =>
            {
                if (message.TryGetValue("key", out var name) && name is string text && MediaKeys.TryGetValue(text, out var key) && TakeKeySlot()) keys.Press(key);
            });
            link.On("openUrl", message =>
            {
                if (!(message.Number("request", 1, long.MaxValue) is long request)) return;
                var error = Open(message);
                Link.Send(error == null ? Json.Message("openUrlResult", "request", request, "ok", true)
                    : Json.Message("openUrlResult", "request", request, "ok", false, "error", error));
            });
        }

        bool TakeKeySlot()
        {
            var now = Stopwatch.GetTimestamp();
            lock (gate)
            {
                while (pressed.Count > 0 && now - pressed.Peek() >= Stopwatch.Frequency) pressed.Dequeue();
                if (pressed.Count >= MaxKeysPerSecond) return false;
                pressed.Enqueue(now);
                return true;
            }
        }

        string Open(Dictionary<string, object> message)
        {
            if (!(message.TryGetValue("url", out var raw) && raw is string text && text.Length <= MaxUrlLength && !text.Any(char.IsControl) &&
                Uri.TryCreate(text, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps) && uri.Host.Length > 0))
                return "invalid";
            if (Link.DesktopLocked) return "locked";
            var now = Stopwatch.GetTimestamp();
            lock (gate)
            {
                if (lastOpen != 0 && now - lastOpen < Stopwatch.Frequency) return "busy";
                lastOpen = now;
            }
            try
            {
                opener.Open(uri.AbsoluteUri);
            }
            catch (Win32Exception)
            {
                return "failed";
            }
            ShowToast(PopupKind.Errors, "Opened a link from " + (Link.Phone?.Name ?? "your phone"), uri.Host);
            return null;
        }
    }
}
