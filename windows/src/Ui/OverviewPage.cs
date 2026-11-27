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
            var active = tiles.Where(tile => tile.Feature.Active).Select(tile => tile.Feature.Title).ToList();
            Text("NowText", "In use: " + string.Join(", ", active));
            Show("NowText", connected && active.Count > 0);
            var reinstalled = Link.PhoneReinstalled && !connected;
            Show("LinkCard", !connected || Link.OverBluetooth);
            Show("ConnectButton", Link.State == LinkState.Disconnected && !reinstalled);
            Show("PairAgainButton", reinstalled);
            Text("LinkTitle", LinkText.State(Link));
            Text("LinkText", LinkText.Detail(Link) ?? "");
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
