using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace Duet
{
    sealed class OverviewPage : Page
    {
        const string Layout = @"
<StackPanel>
  <TextBlock Style='{StaticResource PageTitle}' Text='Overview'/>
  <TextBlock x:Name='NowText' Style='{StaticResource Lead}'/>
  <Border x:Name='LinkCard' Style='{StaticResource Card}'>
    <StackPanel>
      <TextBlock x:Name='LinkTitle' Style='{StaticResource CardTitle}'/>
      <TextBlock x:Name='LinkText' Style='{StaticResource Small}' Margin='0,4,0,0'/>
      <Button x:Name='ConnectButton' Style='{StaticResource Primary}' Margin='0,16,0,0' Content='Connect'/>
      <Button x:Name='PairAgainButton' Style='{StaticResource Primary}' Margin='0,16,0,0' Content='Pair again'/>
    </StackPanel>
  </Border>
  <UniformGrid x:Name='Cards' Columns='2' Margin='-8,0'/>
</StackPanel>";

        sealed class Tile
        {
            public Feature Feature;
            public Border Card;
            public ContentControl Badge;
            public TextBlock Status;
            public Button Action;
            public bool Opens;
        }

        readonly List<Tile> tiles = new List<Tile>();

        public OverviewPage(PhoneLink link, Feature[] features, Func<Feature, bool> hasPage, Action<Feature> open) : base(link, features, Layout)
        {
            On("ConnectButton", link.Reconnect);
            On("PairAgainButton", link.PairAgain);
            var cards = Find<UniformGrid>("Cards");
            cards.SizeChanged += (s, e) => cards.Columns = e.NewSize.Width >= 560 ? 2 : 1;
            foreach (var feature in features.Where(feature => feature.Title != null))
            {
                var tile = new Tile
                {
                    Feature = feature,
                    Badge = new ContentControl { Style = Look("Badge"), Content = "On", Foreground = Token("Live"), Margin = new Thickness(12, 0, 0, 0) },
                    Status = new TextBlock { Style = Look("Small"), Margin = new Thickness(0, 6, 0, 0) },
                    Action = new Button { Style = Look("Secondary"), Margin = new Thickness(0, 16, 0, 0) }
                };
                tile.Opens = hasPage(feature);
                tile.Action.Click += (s, e) =>
                {
                    var action = feature.MainAction;
                    if (action != null) action.Run();
                    else open(feature);
                };
                UIElement title = new TextBlock { Text = feature.Title, Style = Look("CardTitle") };
                if (tile.Opens)
                {
                    var opener = new Button { Content = feature.Title, Style = Look("TitleLink") };
                    AutomationProperties.SetName(opener, "Open " + feature.Title);
                    opener.Click += (s, e) => open(feature);
                    title = opener;
                }
                var head = new DockPanel();
                DockPanel.SetDock(tile.Badge, Dock.Right);
                head.Children.Add(tile.Badge);
                head.Children.Add(title);
                var body = new DockPanel();
                DockPanel.SetDock(tile.Action, Dock.Bottom);
                body.Children.Add(tile.Action);
                body.Children.Add(new StackPanel { Children = { head, tile.Status } });
                tile.Card = new Border { Style = Look("Card"), Margin = new Thickness(8, 0, 8, 16), Child = body };
                cards.Children.Add(tile.Card);
                tiles.Add(tile);
            }
        }

        public override void Render()
        {
            var connected = Link.IsConnected;
            var name = Link.Phone?.Name;
            var active = tiles.Where(tile => tile.Feature.Active).Select(tile => tile.Feature.Title).ToList();
            Text("NowText", !connected ? "Your phone isn't connected right now." : active.Count > 0 ? "In use now: " + string.Join(", ", active) + "." : "Everything is ready. Pick what you'd like to do.");
            var reinstalled = Link.PhoneReinstalled && !connected;
            Show("LinkCard", !connected || Link.OverBluetooth);
            Show("ConnectButton", Link.State == LinkState.Disconnected && !reinstalled);
            Show("PairAgainButton", reinstalled);
            var over = Link.Settings.ConnectOver;
            Text("LinkTitle", reinstalled ? "Duet on " + name + " was reinstalled or reset" : connected ? "Connected over Bluetooth" : Link.State == LinkState.Disconnected ? "Disconnected" : Link.State == LinkState.Connecting ? "Connecting to " + name + "…" : "Looking for " + name + "…");
            Text("LinkText", reinstalled ? "It no longer knows this PC, so Duet can't connect to it. Pair again to use it, or keep waiting if this isn't your phone."
                : connected ? "Some things need Wi-Fi, and each card below says what works now. Put your phone and this PC on the same network to use everything."
                : Link.State == LinkState.Disconnected ? "Duet stays disconnected until you connect again, here or on the phone."
                : Link.State == LinkState.Connecting ? "This usually takes a few seconds."
                : over == ConnectOver.WiFi ? "Open Duet on your phone and keep it on the same Wi-Fi as this PC."
                : Link.BluetoothRadio == BluetoothRadio.Off ? "Open Duet on your phone. Bluetooth is off on this PC, so Duet can only find the phone on the same Wi-Fi."
                : over == ConnectOver.Bluetooth ? "Open Duet on your phone and keep Bluetooth on. The phone needs to be paired with this PC in Windows Bluetooth settings."
                : "Open Duet on your phone. Duet connects over Wi-Fi when both are on the same network, or over Bluetooth when the phone is paired with this PC.");
            foreach (var tile in tiles)
            {
                var status = tile.Feature.Status;
                var action = tile.Feature.MainAction;
                tile.Card.Visibility = status == null ? Visibility.Collapsed : Visibility.Visible;
                tile.Status.Text = status;
                tile.Badge.Visibility = tile.Feature.Active ? Visibility.Visible : Visibility.Collapsed;
                tile.Action.Visibility = action == null && !tile.Opens ? Visibility.Collapsed : Visibility.Visible;
                tile.Action.Content = action?.Label ?? "Open";
                AutomationProperties.SetName(tile.Action, action == null ? "Open " + tile.Feature.Title : action.Label);
            }
        }
    }
}
