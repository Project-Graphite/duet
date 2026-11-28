using System;
using System.Threading.Tasks;
using System.Windows.Media;

namespace Duet
{
    sealed class MediaFeature : Feature
    {
        string artData;
        long basePositionMs;
        DateTime basePositionAt;

        public MediaFeature(PhoneLink link) : base(link)
        {
            link.On("nowPlaying", OnNowPlaying);
            link.SessionClosed += Clear;
            link.Forgotten += Clear;
        }

        public bool Present { get; private set; }
        public string App { get; private set; } = "";
        public string Track { get; private set; } = "";
        public string Artist { get; private set; } = "";
        public string Album { get; private set; } = "";
        public long DurationMs { get; private set; }
        public bool Playing { get; private set; }
        public ImageSource Art { get; private set; }

        public long PositionMs
        {
            get
            {
                var position = Playing ? basePositionMs + (long)(DateTime.UtcNow - basePositionAt).TotalMilliseconds : basePositionMs;
                return DurationMs > 0 ? Math.Min(position, DurationMs) : position;
            }
        }

        public override string Title => "Now playing";

        public override string Glyph => "Music";

        public override string WidgetSize => "wide";

        public override bool WidgetShown => Link.IsConnected && Present;

        public override string Status => Present ? Track : null;

        public override FeatureAction Quick => Present ? new FeatureAction(Playing ? "Pause phone music" : "Play phone music", TogglePlay) : null;

        public override System.Windows.FrameworkElement CreateWidget() => new MediaWidget(Link, this);

        public override System.Windows.FrameworkElement CreateView() => new MediaView(Link, this);

        public void TogglePlay() => Control(Playing ? "pause" : "play");

        public void Control(string action) => Link.Send(Json.Message("mediaControl", "action", action));

        public void Seek(long positionMs)
        {
            Link.Send(Json.Message("mediaControl", "action", "seek", "positionMs", positionMs));
            basePositionMs = positionMs;
            basePositionAt = DateTime.UtcNow;
            Notify();
        }

        void Clear()
        {
            Present = false;
            Playing = false;
            Art = null;
            artData = null;
            Notify();
        }

        void OnNowPlaying(System.Collections.Generic.Dictionary<string, object> message)
        {
            if (message.Str("title") == null && message.Str("app") == null)
            {
                Clear();
                return;
            }
            Present = true;
            App = message.Str("app", 200) ?? "";
            Track = message.Str("title", 512) ?? "";
            Artist = message.Str("artist", 512) ?? "";
            Album = message.Str("album", 512) ?? "";
            DurationMs = message.Number("durationMs", 0, 604800000) ?? 0;
            Playing = message.Bool("playing");
            basePositionMs = message.Number("positionMs", 0, 604800000) ?? 0;
            basePositionAt = DateTime.UtcNow;
            var art = message.Str("art");
            if (art != null && art.Length > 70000) art = null;
            if (art != artData)
            {
                artData = art;
                Art = null;
                if (art != null) ShowArt(art);
            }
            Notify();
        }

        async void ShowArt(string encoded)
        {
            ImageSource art;
            try
            {
                art = await Images.Decode(await Task.Run(() => Convert.FromBase64String(encoded)), 256);
            }
            catch (Exception error) when (Images.Unreadable(error))
            {
                Log.Write("now playing art: " + Log.Describe(error));
                return;
            }
            if (artData != encoded) return;
            Art = art;
            Notify();
        }
    }
}
