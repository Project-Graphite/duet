using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace Duet.E2E
{
    sealed partial class Harness
    {
        static T Named<T>(Page page, string name) where T : class => ((FrameworkElement)page.Content).FindName(name) as T;

        async Task PressMedia(Page page, string button, string action)
        {
            Click(Named<Button>(page, button));
            var sent = await PcSent("mediaControl " + action, message => message.Str("t") == "mediaControl" && message.Str("action") == action);
            Expect(!sent.ContainsKey("positionMs"), "mediaControl " + action + " without a position, got " + Json.Write(sent));
        }

        async Task FakeMedia()
        {
            var media = Of<MediaFeature>();
            var art = Picture(Colors.MediumPurple, true, 256);
            Func<bool, long, Dictionary<string, object>> playing = (isPlaying, position) =>
                Json.Message("nowPlaying", "app", "Tunes", "title", "Blue Hour", "artist", "Nova", "album", "Dusk", "durationMs", 200000, "positionMs", position, "playing", isPlaying, "art", art);
            Expect(!media.Present && !media.WidgetShown && media.Quick == null, "nothing shown before the phone reports music");
            var window = new MainWindow(link, features);
            try
            {
                fakeSession.Write(playing(true, 30000));
                await Until("now playing with its art decoded", () => media.Present && media.Art != null, 5);
                Expect(media.WidgetShown && media.Quick.Label == "Pause phone media", "the widget shown and Quick to pause while playing");
                var widget = Descendants<MediaWidget>(CurrentPage(window)).Single();
                var frame = (FrameworkElement)((FrameworkElement)widget.Parent).Parent;
                await Until("the widget to show the track", () => Named<TextBlock>(widget, "TrackTitle").Text == "Blue Hour" && Named<Border>(widget, "ArtTile").Background is ImageBrush, 5);
                Expect(Named<TextBlock>(widget, "TrackSubtitle").Text == "Nova · Tunes" && frame.Visibility == Visibility.Visible, "the widget to show artist and app, and be visible");
                Snapshot(window, "m-check");

                var seek = Named<Slider>(widget, "SeekBar");
                await Until("the position to advance locally while playing", () => seek.Value >= 31000, 5);
                await PressMedia(widget, "PlayButton", "pause");
                await PressMedia(widget, "PreviousButton", "previous");
                await PressMedia(widget, "NextButton", "next");
                seek.Value = 150000;
                seek.RaiseEvent(new DragCompletedEventArgs(0, 0, false));
                var sought = await PcSent("mediaControl seek", message => message.Str("t") == "mediaControl" && message.Str("action") == "seek");
                Expect(sought.Long("positionMs") == 150000, "seek to send the released position, got " + Json.Write(sought));

                fakeSession.Write(playing(false, 90000));
                await Until("the widget to show paused", () => System.Windows.Automation.AutomationProperties.GetName(Named<Button>(widget, "PlayButton")) == "Play" && Math.Abs(seek.Value - 90000) < 1000, 5);
                await Task.Delay(1200);
                Expect(Math.Abs(seek.Value - 90000) < 600 && media.Quick.Label == "Play phone media", "the position to hold while paused");
                await PressMedia(widget, "PlayButton", "play");

                var tile = Named<Border>(widget, "ArtTile");
                tile.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonUpEvent });
                Expect(CurrentPage(window) is ComposedPage audioPage && audioPage.Features.Contains(media), "a tap on the art to open the now playing view, got " + CurrentPage(window).GetType().Name);
                var view = ((ComposedPage)CurrentPage(window)).Hosted<MediaView>();
                Expect(Named<TextBlock>(view, "TrackTitle").Text == "Blue Hour" && Named<TextBlock>(view, "TrackSubtitle").Text == "Nova · Dusk" && Named<TextBlock>(view, "AppName").Text == "Tunes"
                    && Named<Border>(view, "ArtTile").Background is ImageBrush && Named<UIElement>(view, "Player").Visibility == Visibility.Visible, "the view to show the track, album, app and art");
                await RenderStates("media-playing", "Audio");
                await PressMedia(view, "PlayButton", "play");
                await PressMedia(view, "PreviousButton", "previous");
                await PressMedia(view, "NextButton", "next");
                var viewSeek = Named<Slider>(view, "SeekBar");
                viewSeek.Value = 60000;
                viewSeek.RaiseEvent(new DragCompletedEventArgs(0, 0, false));
                Expect((await PcSent("the view's seek", message => message.Str("action") == "seek")).Long("positionMs") == 60000, "the view's seek to send its position");

                fakeSession.Write(Json.Message("nowPlaying"));
                await Until("nothing playing", () => !media.Present, 5);
                Expect(!media.WidgetShown && media.Quick == null && Named<UIElement>(view, "NothingPlaying").Visibility == Visibility.Visible
                    && Named<UIElement>(view, "Player").Visibility == Visibility.Collapsed, "an empty nowPlaying to hide the player and show the empty view");
                Snapshot(window, "m-empty-view");
                await RenderStates("media-empty", "Audio");
                Navigate(window, "Home");
                Expect(frame.Visibility == Visibility.Collapsed, "an empty nowPlaying to hide the widget");
            }
            finally
            {
                window.Close();
            }

            try
            {
                foreach (var theme in new[] { "light", "dark" })
                {
                    Design.Use(theme);
                    var themed = new MainWindow(link, features);
                    try
                    {
                        fakeSession.Write(playing(true, 64000));
                        fakeSession.Write(Json.Message("appIcon", "package", "com.chat", "png", Picture(Colors.DodgerBlue, false, 96)));
                        PhoneNotifies("m1", "com.chat", "Chatty", "Sam", "Are you coming tonight?", PhoneAction("reply", "Reply", true), PhoneAction("mark", "Mark as read"));
                        await Until("art and the notification", () => media.Art != null && Of<NotificationsFeature>().Items.Any(n => n.Icon != null), 5);
                        Snapshot(themed, "m-" + theme + "-dashboard");
                        Navigate(themed, "Audio");
                        Snapshot(themed, "m-" + theme + "-view");
                    }
                    finally
                    {
                        themed.Close();
                        Of<NotificationsFeature>().Clear();
                    }
                }
            }
            finally
            {
                Design.Use("system");
                fakeSession.Write(Json.Message("nowPlaying"));
                await Until("nothing playing again", () => !media.Present, 5);
            }
        }
    }
}
