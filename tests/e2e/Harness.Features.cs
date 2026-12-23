using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace Duet.E2E
{
    sealed partial class Harness
    {
        static string[] VisibleNav(MainWindow window) => NavItems(window).Where(nav => nav.Visibility == Visibility.Visible).Select(nav => (string)nav.Content).ToArray();

        static string[] Selected(Dictionary<string, object> features) => ((object[])features["selected"]).Cast<string>().ToArray();

        Task<Dictionary<string, object>> PcFeatures(string when, long after) => PcSent("features " + when, message => message.Str("t") == "features" && message.Long("changed") > after);

        static void Flip(ToggleButton toggle, bool on)
        {
            toggle.IsChecked = on;
            Click(toggle);
        }

        [DllImport("user32.dll")]
        static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint key);

        [DllImport("user32.dll")]
        static extern bool UnregisterHotKey(IntPtr window, int id);

        static bool Taken(Chord chord)
        {
            if (!RegisterHotKey(IntPtr.Zero, 1, chord.Modifiers, (uint)chord.VirtualKey)) return true;
            UnregisterHotKey(IntPtr.Zero, 1);
            return false;
        }

        async Task FakeFeatures()
        {
            if (fake == null) await FakePair();
            var window = new MainWindow(link, features);
            try
            {
                var everything = VisibleNav(window);
                Expect(!link.OnlySelected && everything.SequenceEqual(new[] { "Home", "Messages", "Calls", "Notifications", "Photos", "Files", "Screens", "Audio", "Camera", "Phone", "Settings" }),
                    "every page while the mode is off, got " + string.Join(", ", everything));
                Navigate(window, "Settings");
                var only = OnPage<ToggleButton>(window, "OnlySwitch");
                var switches = OnPage<StackPanel>(window, "FeatureSwitches");
                var choices = switches.Children.OfType<ToggleButton>().ToArray();
                Expect(only.IsChecked == false && switches.Visibility == Visibility.Collapsed && choices.Select(choice => (string)choice.Content).SequenceEqual(link.Choices.Select(choice => choice.Title)),
                    "the switch off and one hidden switch per feature");

                Expect(choices.Single(choice => (string)choice.Content == "Agents").Visibility == Visibility.Collapsed, "no switch for Agents while its extension is off");
                var keys = features.Hotkeys.Bindings;
                for (var index = 0; index < keys.Length; index++) link.Settings.Hotkeys[keys[index].Id] = "Ctrl+Alt+Shift+F" + (13 + index);
                features.Hotkeys.Start();
                Expect(keys.All(key => key.Problem == null && Taken(features.Hotkeys.ChordOf(key))), "every shortcut registered while every feature is on, got " + string.Join(" ", keys.Select(key => key.Problem)));

                Flip(only, true);
                var first = await PcFeatures("after the switch", 0);
                Expect(first.Bool("only") && Selected(first).SequenceEqual(link.Choices.Select(choice => choice.Id)) && first.Long("changed") > 0,
                    "the PC to send the mode with every feature selected, got " + Json.Write(first));
                Expect(switches.Visibility == Visibility.Visible && choices.All(choice => choice.IsChecked == true) && VisibleNav(window).SequenceEqual(everything),
                    "turning the mode on to tick every feature and keep every page");
                Snapshot(window, "features-all-selected");

                Flip(choices.Single(choice => (string)choice.Content == "Camera"), false);
                var second = await PcFeatures("after unticking Camera", first.Long("changed"));
                Expect(!Selected(second).Contains("camera") && !VisibleNav(window).Contains("Camera"),
                    "unticking Camera to send a newer selection without it and remove its page, got " + Json.Write(second));

                var chosen = new[] { "audio", "messages", "futureFeature" };
                var fromPhone = second.Long("changed") + 60000;
                fakeSession.Write(Json.Message("features", "only", true, "selected", chosen, "changed", fromPhone));
                await Until("the phone's newer selection to be adopted", () => link.Settings.FeaturesSelected.SequenceEqual(chosen), 5);
                Expect(Settings.Load().FeaturesChanged == fromPhone && Settings.Load().FeaturesOnly, "the phone's selection to be saved with its time");
                Expect(VisibleNav(window).SequenceEqual(new[] { "Home", "Messages", "Audio", "Phone", "Settings" }), "only the selected pages, Phone and Settings, got " + string.Join(", ", VisibleNav(window)));
                Expect(choices.Where(choice => choice.IsChecked == true).Select(choice => (string)choice.Content).SequenceEqual(new[] { "Phone audio", "Messages" }), "the switches to follow the phone's selection");
                var popups = OnPage<StackPanel>(window, "PopupSwitches").Children.OfType<ToggleButton>().Where(toggle => toggle.Visibility == Visibility.Visible).Select(toggle => (string)toggle.Content).ToArray();
                Expect(popups.Contains("New messages") && !popups.Contains("Incoming calls") && !popups.Contains("Windows banners") && !popups.Contains("New screenshots") && !popups.Contains("PC ringing window"),
                    "only the pop-up kinds of selected features, got " + string.Join(", ", popups));
                Expect(OnPage<TextBlock>(window, "NoExtensions").Visibility == Visibility.Visible, "the Agents extension removed from Settings");
                Snapshot(window, "features-limited-settings");

                Expect(keys.Where(key => Taken(features.Hotkeys.ChordOf(key))).Select(key => key.Id).SequenceEqual(new[] { "Audio" }), "only the selected feature's shortcut kept, got " + string.Join(", ", keys.Where(key => Taken(features.Hotkeys.ChordOf(key))).Select(key => key.Id)));

                var notifications = Of<NotificationsFeature>().Items.Count;
                var pressed = mediaKeys.Pressed.Count;
                fakeSession.Write(Json.Message("features", "only", false, "selected", new string[0], "changed", 1));
                fakeSession.Write(Json.Message("notification", "key", "features", "app", "E2E", "title", "Hidden", "text", "Notifications are off", "time", 1795000000000));
                fakeSession.Write(Json.Message("ringState", "ringing", true));
                fakeSession.Write(Json.Message("pcMediaKey", "key", "mute"));
                fakeSession.Write(Json.Message("screenRequest", "on", true));
                fakeSession.Write(Json.Message("openUrl", "request", 7001, "url", "ftp://example.com/off"));
                fakeSession.Write(Json.Message("battery", "level", 55, "charging", false));
                await Until("the battery level after the ignored messages", () => Of<BatteryFeature>().Level == 55, 5);
                Expect(link.OnlySelected && link.Settings.FeaturesChanged == fromPhone, "an older selection from the phone to be ignored");
                Expect(Of<NotificationsFeature>().Items.Count == notifications && !Of<RingFeature>().Ringing && mediaKeys.Pressed.Count == pressed && Of<ScreenFeature>().State == StreamState.Idle,
                    "messages for features that are off to be ignored");
                await PcSendsNo("openUrlResult", 1500);

                Navigate(window, "Home");
                var tray = features.Groups.SelectMany(group => group.Where(feature => feature.Included).SelectMany(feature => feature.TrayItems())).Select(item => item.Label).ToArray();
                Expect(tray.Contains("Play phone audio") && !tray.Contains("Show phone screen") && !tray.Contains("Send files") && !tray.Contains("Send clipboard"), "only the selected features' tray items, got " + string.Join(", ", tray));
                var palette = (CommandPalette)Root(window).FindName("OverlayPalette");
                palette.Open();
                var rows = PaletteRows((ListBox)((FrameworkElement)palette.Content).FindName("Results"));
                Expect(rows.Contains("Audio") && rows.Contains("Play phone audio") && !rows.Contains("Screens") && !rows.Contains("Ring phone") && !rows.Contains("Show phone screen") && !rows.Contains("Send clipboard"),
                    "the palette to offer only selected views and actions, got " + string.Join(", ", rows));
                palette.Press(System.Windows.Input.Key.Escape);
                Snapshot(window, "features-limited-home");
                Navigate(window, "Audio");
                Expect(Descendants<AudioView>(CurrentPage(window)).Single().Visibility == Visibility.Visible && Descendants<MediaView>(CurrentPage(window)).Single().Visibility == Visibility.Collapsed,
                    "the Audio page to keep Phone audio and drop Phone media");
                Snapshot(window, "features-limited-audio");

                link.Disconnect();
                link.Reconnect();
                await AcceptFakeReconnect();
                var seen = new List<Dictionary<string, object>>();
                while (seen.LastOrDefault()?.Str("t") != "features") seen.Add(await fakeSession.ReadAsync(10));
                Expect(seen.Last().Bool("only") && Selected(seen.Last()).SequenceEqual(chosen) && seen.Last().Long("changed") == fromPhone, "the PC to send its selection after the welcome, got " + Json.Write(seen.Last()));
                Expect(seen.All(message => message.Str("t") != "pcRingState"), "a feature that is off to send nothing when the phone connects");
                Expect(VisibleNav(window).SequenceEqual(new[] { "Home", "Messages", "Audio", "Phone", "Settings" }), "the pages still limited after reconnecting");

                fakeSession.Write(Json.Message("features", "only", false, "selected", chosen, "changed", fromPhone + 1));
                await PcSent("pcRingState once Find & lock is back", message => message.Str("t") == "pcRingState");
                Expect(!link.OnlySelected && VisibleNav(window).SequenceEqual(everything), "every page back once the phone turns the mode off, got " + string.Join(", ", VisibleNav(window)));
                fakeSession.Write(Json.Message("ringState", "ringing", true));
                await Until("a feature that is back to take its messages", () => Of<RingFeature>().Ringing, 5);
                fakeSession.Write(Json.Message("ringState", "ringing", false));
                fakeSession.Write(Json.Message("battery", "level", 80, "charging", false));
                await Until("the ring state and battery to settle", () => !Of<RingFeature>().Ringing && Of<BatteryFeature>().Level == 80, 5);
                Navigate(window, "Settings");
                Expect(only.IsChecked == false && switches.Visibility == Visibility.Collapsed, "the switch off again in Settings");
            }
            finally
            {
                if (link.OnlySelected) link.LimitFeatures(false);
                features.Hotkeys.Shutdown();
                link.Settings.Hotkeys.Clear();
                window.Close();
            }
        }
    }
}
