using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Duet
{
    abstract class MediaPage : Page
    {
        static readonly Key[] SeekKeys = { Key.Left, Key.Right, Key.Up, Key.Down, Key.Home, Key.End, Key.PageUp, Key.PageDown };

        protected readonly MediaFeature Media;
        readonly DispatcherTimer clock = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        ImageSource shownArt;
        bool dragging;

        protected MediaPage(PhoneLink link, MediaFeature media, string layout) : base(link, new Feature[] { media }, layout)
        {
            Media = media;
            On("PreviousButton", () => media.Control("previous"));
            On("PlayButton", media.TogglePlay);
            On("NextButton", () => media.Control("next"));
            var seek = Find<Slider>("SeekBar");
            seek.AddHandler(Thumb.DragStartedEvent, new DragStartedEventHandler((s, e) => dragging = true));
            seek.AddHandler(Thumb.DragCompletedEvent, new DragCompletedEventHandler((s, e) =>
            {
                dragging = false;
                media.Seek((long)seek.Value);
            }));
            seek.KeyUp += (s, e) =>
            {
                if (SeekKeys.Contains(e.Key)) media.Seek((long)seek.Value);
            };
            clock.Tick += (s, e) => Tick();
        }

        protected abstract string Subtitle { get; }

        protected override void Hidden() => clock.Stop();

        public override void Render()
        {
            Text("TrackTitle", Media.Track);
            Text("TrackSubtitle", Subtitle);
            if (Media.Art != shownArt)
            {
                shownArt = Media.Art;
                var tile = Find<Border>("ArtTile");
                if (shownArt == null) tile.SetResourceReference(Border.BackgroundProperty, "SurfaceRaised");
                else tile.Background = new ImageBrush(shownArt) { Stretch = Stretch.UniformToFill };
                Show("ArtFallback", shownArt == null);
            }
            var play = Find<ButtonBase>("PlayButton");
            Design.SetGlyph(play, (Geometry)Design.Shared[Media.Playing ? "Icon.Pause" : "Icon.Play"]);
            AutomationProperties.SetName(play, Media.Playing ? "Pause" : "Play");
            var seek = Find<Slider>("SeekBar");
            seek.Maximum = Math.Max(1, Media.DurationMs);
            seek.IsEnabled = Media.DurationMs > 0;
            clock.IsEnabled = Media.Playing;
            Tick();
        }

        void Tick()
        {
            var seek = Find<Slider>("SeekBar");
            if (!dragging) seek.Value = Math.Min(seek.Maximum, Media.PositionMs);
            Text("PositionText", Clock((long)seek.Value) + " / " + Clock(Media.DurationMs));
        }

        static string Clock(long milliseconds)
        {
            var time = TimeSpan.FromMilliseconds(milliseconds);
            return time.TotalHours >= 1 ? time.ToString(@"h\:mm\:ss") : time.ToString(@"m\:ss");
        }
    }
}
