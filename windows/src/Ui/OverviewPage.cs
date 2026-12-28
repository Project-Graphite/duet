using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace Duet
{
    partial class Settings
    {
        public List<string> HandsFreeCardDismissed = new List<string>();
    }

    sealed class OverviewPage : Page
    {
        const double RoomForShelves = 640;
        const double RoomForPairs = 600;
        const double WidestFeed = 1100;
        const double RoomForTiles = 820;
        const double Gap = 12;

        static readonly string Layout = @"
<DockPanel x:Name='Board'>
  <Border x:Name='LinkCard' DockPanel.Dock='Top' Style='{DynamicResource Panel}'>
    <DockPanel>
      <StackPanel DockPanel.Dock='Right' Orientation='Horizontal' VerticalAlignment='Center' Margin='16,0,0,0'>
        <Button x:Name='ConnectButton' Style='{DynamicResource AccentButton}' Content='Connect'/>
        <Button x:Name='PairAgainButton' Style='{DynamicResource AccentButton}' Content='Pair again'/>
      </StackPanel>
      <StackPanel VerticalAlignment='Center'>
        <TextBlock x:Name='LinkTitle' Style='{DynamicResource Headline}'/>
        <TextBlock x:Name='LinkText' Style='{DynamicResource Muted}' Margin='0,2,0,0'/>
      </StackPanel>
    </DockPanel>
  </Border>
  <Border x:Name='HandsFreeCard' DockPanel.Dock='Top' Style='{DynamicResource Panel}' Visibility='Collapsed'>
    <DockPanel>
      <StackPanel DockPanel.Dock='Right' Orientation='Horizontal' VerticalAlignment='Center' Margin='16,0,0,0'>
        <Button x:Name='HandsFreeSetUp' Style='{DynamicResource AccentButton}' Content='Set up'/>
        <Button x:Name='HandsFreeDismiss' Style='{DynamicResource SubtleButton}' Margin='8,0,0,0' Content='Dismiss'/>
      </StackPanel>
      <StackPanel VerticalAlignment='Center'>
        <TextBlock Style='{DynamicResource Headline}' Text='Set up hands-free'/>
        <TextBlock Style='{DynamicResource Muted}' Margin='0,2,0,0' Text='Your phone is connected by USB. Set up Hands-free extras to share and control its screen without confirming on your phone.'/>
      </StackPanel>
    </DockPanel>
  </Border>
  <UniformGrid x:Name='Tiles' DockPanel.Dock='Top' AutomationProperties.Name='Quick actions'/>
  <ScrollViewer x:Name='Side' DockPanel.Dock='Right' Style='{DynamicResource Scroller}' Margin='12,0,0,0'>
    <StackPanel>
      <Border x:Name='Playing' Style='{DynamicResource Panel}' Padding='16,16,16,8' Visibility='Collapsed'><ContentControl x:Name='Player' Focusable='False'/></Border>
      <WrapPanel x:Name='Shelves'/>
    </StackPanel>
  </ScrollViewer>
  <Border Style='{DynamicResource Panel}' Padding='8,16,0,8' Margin='0'>
  <DockPanel>
  <TextBlock DockPanel.Dock='Top' Style='{DynamicResource BodyStrong}' Margin='12,0,0,8' Text='What&#8217;s new'/>
  <Grid>
    <ContentControl x:Name='Quiet' Style='{DynamicResource Empty}' VerticalAlignment='Center' duet:Design.Glyph='{DynamicResource Icon.Bell}' Visibility='Collapsed'/>
    <StackPanel x:Name='FeedSkeleton' Margin='12,8' Visibility='Collapsed'>"
            + string.Concat(Enumerable.Repeat(@"
      <DockPanel Margin='0,0,0,20'>
        <Border DockPanel.Dock='Left' Style='{DynamicResource Skeleton}' Width='36' Height='36' CornerRadius='18' Margin='0,0,12,0'/>
        <StackPanel VerticalAlignment='Center'><Border Style='{DynamicResource Skeleton}' Width='140' Height='12' HorizontalAlignment='Left' Margin='0,0,0,8'/><Border Style='{DynamicResource Skeleton}' Width='220' Height='10' HorizontalAlignment='Left' Margin='0'/></StackPanel>
      </DockPanel>", 6)) + @"
    </StackPanel>
    <ScrollViewer x:Name='Stream' Style='{DynamicResource Scroller}' Padding='0,0,8,0' AutomationProperties.Name='What&apos;s new'/>
  </Grid>
  </DockPanel>
  </Border>
</DockPanel>";

        sealed class Shelf
        {
            public Feature Feature;
            public Page Body;
            public FrameworkElement Frame;
            public TextBlock Status;
        }

        readonly Settings settings;
        readonly Features features;
        readonly FeedList feed = new FeedList();
        readonly List<Shelf> shelves = new List<Shelf>();
        readonly List<Tuple<Feature, HomeTile>> tiles = new List<Tuple<Feature, HomeTile>>();
        readonly MediaFeature media;
        readonly MediaWidget player;
        readonly SetupFeature setup;
        readonly Action openSetup;
        bool watchingUsb;

        public OverviewPage(PhoneLink link, Features features, Func<Feature, bool> hasPage, Action<Feature> open) : base(link, features.All, Layout)
        {
            this.features = features;
            settings = link.Settings;
            if (settings.HandsFreeCardDismissed == null) settings.HandsFreeCardDismissed = new List<string>();
            setup = features.All.OfType<SetupFeature>().FirstOrDefault();
            if (setup != null && hasPage(setup)) openSetup = () => open(setup);
            On("HandsFreeSetUp", () => openSetup());
            On("HandsFreeDismiss", () =>
            {
                settings.HandsFreeCardDismissed.Add(link.Phone.Id);
                settings.Save();
                Refresh();
            });
            On("ConnectButton", link.Reconnect);
            On("PairAgainButton", link.PairAgain);
            Find<ScrollViewer>("Stream").Content = feed;
            foreach (var feature in features.All)
                if (feature.CreateShelf() is Page body) shelves.Add(Build(feature, body, () => open(feature)));
            media = features.All.OfType<MediaFeature>().Single();
            Find<ContentControl>("Player").Content = player = new MediaWidget(link, media);
            foreach (var rail in features.PhonePages)
            {
                var tile = Tile(rail.Lead, rail.Short, rail.Lead.Glyph, () => rail.Primary()?.Run(), shown =>
                {
                    var next = rail.Primary();
                    var status = rail.Lead.Status;
                    shown.Show(next?.Label ?? rail.Short, string.IsNullOrEmpty(status) || status == "Ready" || status == "Off" ? next?.Label : status, rail.Lead.Active, next?.Enabled == true);
                });
                if (rail.Lead != features.Phone.Lead) Doors[rail] = tile.AddDoor(rail.Title);
            }
            var status = features.All.OfType<StatusFeature>().Single();
            Tile(status, "Do Not Disturb", "Moon", () => status.Dnd.Set(Quiet(status) ? "off" : "priority"), shown =>
            {
                var mode = status.Dnd.Value as string;
                shown.Show("Do Not Disturb", !Quiet(status) ? "Off" : mode == "priority" ? "Priority only" : mode == "alarms" ? "Alarms only" : "Silent", Quiet(status), Link.IsConnected && status.Dnd.Changeable);
            });
            var clipboard = features.All.OfType<ClipboardFeature>().Single();
            Tile(clipboard, "Clipboard", clipboard.Glyph, clipboard.SendClipboard, shown => shown.Show("Send clipboard", "Send to phone", false, Link.IsConnected));
            Fill(Find<FrameworkElement>("Board"));
            SizeChanged += (s, e) =>
            {
                if (e.WidthChanged) ShowSides();
            };
        }

        public Dictionary<RailPage, Button> Doors { get; } = new Dictionary<RailPage, Button>();

        static bool Quiet(StatusFeature status) => status.Dnd.Value is string mode && mode != "off";

        HomeTile Tile(Feature feature, string name, string glyph, Action run, Action<HomeTile> render)
        {
            var tile = new HomeTile(name, glyph, run, render);
            Find<Panel>("Tiles").Children.Add(tile);
            tiles.Add(Tuple.Create(feature, tile));
            return tile;
        }

        Shelf Build(Feature feature, Page body, Action open)
        {
            var heading = new Button { Content = feature.Title, Style = Look("LinkHeading"), ToolTip = "Open " + feature.Title };
            AutomationProperties.SetName(heading, "Open " + feature.Title);
            heading.Click += (s, e) => open();
            var status = new TextBlock { Style = Look("Muted"), VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(status, Dock.Right);
            var frame = new Border { Style = Look("Panel"), Padding = new Thickness(16), Child = new StackPanel { Children = { new DockPanel { Margin = new Thickness(0, 0, 0, 10), Children = { status, heading } }, body } } };
            Find<Panel>("Shelves").Children.Add(frame);
            return new Shelf { Feature = feature, Body = body, Frame = frame, Status = status };
        }

        void ShowSides()
        {
            var side = Find<ScrollViewer>("Side");
            side.Visibility = ActualWidth == 0 || ActualWidth >= RoomForShelves ? Visibility.Visible : Visibility.Collapsed;
            var width = Math.Floor(Math.Max(240, Math.Max(Math.Min(320, ActualWidth * 0.38), Math.Min(900, ActualWidth - WidestFeed))));
            side.Width = width;
            var offered = shelves.Where(shelf => shelf.Feature.Included).ToList();
            for (var index = 0; index < offered.Count; index++)
            {
                var paired = width >= RoomForPairs && index >= offered.Count % 2;
                offered[index].Frame.Width = paired ? Math.Floor((width - Gap) / 2) : width;
                offered[index].Frame.Margin = new Thickness(0, 0, paired && (index - offered.Count % 2) % 2 == 0 ? Gap : 0, Gap);
            }
            var visible = tiles.Select(tile => tile.Item2).Where(tile => tile.Visibility == Visibility.Visible).ToList();
            var columns = ActualWidth == 0 || ActualWidth >= RoomForTiles || visible.Count <= 3 ? Math.Max(1, visible.Count) : (visible.Count + 1) / 2;
            Find<UniformGrid>("Tiles").Columns = columns;
            for (var index = 0; index < visible.Count; index++) visible[index].Margin = new Thickness(Gap * (index % columns) / columns, 0, Gap * (columns - 1 - index % columns) / columns, Gap);
        }

        protected override IEnumerable<UIElement> Arriving() => tiles.Select(tile => tile.Item2).Concat<UIElement>(feed.Children.Cast<UIElement>()).Concat(shelves.Select(shelf => shelf.Frame));

        protected override void Shown()
        {
            player.Attach();
            foreach (var shelf in shelves) shelf.Body.Attach();
            foreach (var feature in features.Included) feature.LoadFeed();
        }

        void WatchUsb(bool watching)
        {
            if (watchingUsb == watching) return;
            watchingUsb = watching;
            setup.WatchUsb(watching);
        }

        protected override void Hidden()
        {
            if (setup != null) WatchUsb(false);
            player.Detach();
            foreach (var shelf in shelves) shelf.Body.Detach();
        }

        public override void Render()
        {
            var connected = Link.IsConnected;
            var reinstalled = Link.PhoneReinstalled && !connected;
            Show("LinkCard", !connected || Link.OverBluetooth || Link.OverAway);
            Show("ConnectButton", Link.State == LinkState.Disconnected && !reinstalled);
            Show("PairAgainButton", reinstalled);
            Text("LinkTitle", LinkText.State(Link));
            Text("LinkText", LinkText.Detail(Link) ?? "");
            var handsFree = openSetup != null && setup.Included && connected && !Link.OverAway && Link.Grants?.Complete == false && !settings.HandsFreeCardDismissed.Contains(Link.Phone.Id);
            if (openSetup != null) WatchUsb(handsFree);
            Show("HandsFreeCard", handsFree && (setup.Usb == UsbState.NeedsAllow || setup.Usb == UsbState.Ready));
            foreach (var tile in tiles)
            {
                tile.Item2.Visibility = tile.Item1.Included && tile.Item1.Offered ? Visibility.Visible : Visibility.Collapsed;
                tile.Item2.Render();
            }
            ShowSides();
            Show("Playing", connected && media.Included && media.Present);
            foreach (var shelf in shelves)
            {
                Design.Reveal(shelf.Frame, shelf.Feature.Included);
                shelf.Status.Text = shelf.Feature.Status == "Ready" ? "" : shelf.Feature.Status ?? "";
            }
            var included = features.Included;
            feed.Show(included.SelectMany(feature => feature.Feed()));
            var loading = feed.Count == 0 && connected && included.Any(feature => feature.FeedLoading);
            Show("FeedSkeleton", loading);
            Show("Quiet", feed.Count == 0 && !loading);
            var quiet = Find<ContentControl>("Quiet");
            quiet.Content = connected ? "All caught up" : "Nothing here yet";
            quiet.Tag = connected ? "New texts, calls and notifications show up here." : "Texts, calls and notifications show up here once your phone connects.";
        }
    }
}
