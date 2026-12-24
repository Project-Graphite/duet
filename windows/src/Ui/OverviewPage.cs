using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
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
        const double ShelfGap = 24;
        const double Bar = 12;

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
        <TextBlock Style='{DynamicResource Muted}' Margin='0,2,0,0' Text='Your phone is on a USB cable. One setup lets Duet share the screen and take control without a tap on the phone.'/>
      </StackPanel>
    </DockPanel>
  </Border>
  <ContentControl x:Name='ActionBar' DockPanel.Dock='Top' Margin='0,0,0,12' Focusable='False'/>
  <ScrollViewer x:Name='Side' DockPanel.Dock='Right' Style='{DynamicResource Scroller}' Margin='20,0,0,0' Padding='0,0,12,0'><WrapPanel x:Name='Shelves'/></ScrollViewer>
  <Grid>
    <ContentControl x:Name='Quiet' Style='{DynamicResource Empty}' VerticalAlignment='Center' duet:Design.Glyph='{DynamicResource Icon.Bell}' Visibility='Collapsed'/>
    <StackPanel x:Name='FeedSkeleton' Margin='12,8' Visibility='Collapsed'>"
            + string.Concat(Enumerable.Repeat(@"
      <DockPanel Margin='0,0,0,20'>
        <Border DockPanel.Dock='Left' Style='{DynamicResource Skeleton}' Width='36' Height='36' CornerRadius='18' Margin='0,0,12,0'/>
        <StackPanel VerticalAlignment='Center'><Border Style='{DynamicResource Skeleton}' Width='140' Height='12' HorizontalAlignment='Left' Margin='0,0,0,8'/><Border Style='{DynamicResource Skeleton}' Width='220' Height='10' HorizontalAlignment='Left' Margin='0'/></StackPanel>
      </DockPanel>", 6)) + @"
    </StackPanel>
    <ScrollViewer x:Name='Stream' Style='{DynamicResource Scroller}' Padding='0,0,12,0' AutomationProperties.Name='What is new'/>
  </Grid>
</DockPanel>";

        sealed class Shelf
        {
            public Feature Feature;
            public Page Body;
            public FrameworkElement Frame;
            public TextBlock Status;
        }

        readonly Settings settings;
        readonly Feature[] features;
        readonly FeedList feed = new FeedList();
        readonly List<Shelf> shelves = new List<Shelf>();
        readonly List<Tuple<Feature, Button>> quick = new List<Tuple<Feature, Button>>();
        readonly SetupFeature setup;
        readonly Action openSetup;
        bool watchingUsb;
        bool offersActions;

        public OverviewPage(PhoneLink link, Feature[] features, Func<Feature, bool> hasPage, Action<Feature> open) : base(link, features, Layout)
        {
            this.features = features;
            settings = link.Settings;
            if (settings.HandsFreeCardDismissed == null) settings.HandsFreeCardDismissed = new List<string>();
            setup = features.OfType<SetupFeature>().FirstOrDefault();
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
            foreach (var feature in features)
                if (feature.CreateShelf() is Page body) shelves.Add(Build(feature, body, () => open(feature)));
            var actions = new ActionRow(Look("Chip"));
            Find<ContentControl>("ActionBar").Content = actions;
            foreach (var feature in features.Where(feature => feature.Title != null))
            {
                var chip = new Button { Style = Look("Chip"), Margin = new Thickness(0), VerticalAlignment = VerticalAlignment.Center };
                Design.SetGlyph(chip, (Geometry)Design.Shared["Icon." + feature.Glyph]);
                chip.Click += (s, e) => (feature.MainAction ?? feature.Quick)?.Run();
                actions.Add(chip);
                quick.Add(Tuple.Create(feature, chip));
            }
            Fill(Find<FrameworkElement>("Board"));
            SizeChanged += (s, e) =>
            {
                if (e.WidthChanged) ShowSides();
            };
        }

        Shelf Build(Feature feature, Page body, Action open)
        {
            var heading = new Button { Content = feature.Title, Style = Look("LinkHeading"), ToolTip = "Open " + feature.Title };
            AutomationProperties.SetName(heading, "Open " + feature.Title);
            heading.Click += (s, e) => open();
            var status = new TextBlock { Style = Look("Muted"), VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(status, Dock.Right);
            var frame = new StackPanel { Children = { new DockPanel { Margin = new Thickness(0, 0, 0, 10), Children = { status, heading } }, body } };
            Find<Panel>("Shelves").Children.Add(frame);
            return new Shelf { Feature = feature, Body = body, Frame = frame, Status = status };
        }

        public void OfferActions(bool offer)
        {
            offersActions = offer;
            ShowSides();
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
                offered[index].Frame.Width = paired ? Math.Floor((width - Bar - ShelfGap) / 2) : width - Bar;
                offered[index].Frame.Margin = new Thickness(0, 0, paired && (index - offered.Count % 2) % 2 == 0 ? ShelfGap : 0, ShelfGap);
            }
            Find<UIElement>("ActionBar").Visibility = Link.IsConnected && offersActions ? Visibility.Visible : Visibility.Collapsed;
        }

        protected override IEnumerable<UIElement> Arriving() => feed.Children.Cast<UIElement>().Concat(shelves.Select(shelf => shelf.Frame));

        protected override void Shown()
        {
            foreach (var shelf in shelves) shelf.Body.Attach();
            foreach (var feature in features.Where(feature => feature.Included)) feature.LoadFeed();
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
            ShowSides();
            foreach (var item in quick)
            {
                var action = item.Item1.Included ? item.Item1.MainAction ?? item.Item1.Quick : null;
                item.Item2.Content = action?.Label;
                item.Item2.Visibility = action == null ? Visibility.Collapsed : Visibility.Visible;
                AutomationProperties.SetName(item.Item2, action?.Label ?? "");
            }
            foreach (var shelf in shelves)
            {
                Design.Reveal(shelf.Frame, shelf.Feature.Included);
                shelf.Status.Text = shelf.Feature.Status ?? "";
            }
            var included = features.Where(feature => feature.Included).ToList();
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
