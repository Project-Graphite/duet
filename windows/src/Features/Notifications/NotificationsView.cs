using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace Duet
{
    sealed class NotificationsView : Page
    {
        public const string Tile = @"
<Border Width='36' Height='36' CornerRadius='10' Background='{DynamicResource SurfaceRaised}' VerticalAlignment='Top' Margin='0,2,12,0'>
  <Grid>
    <Path x:Name='Fallback' Style='{DynamicResource Icon}' Data='{DynamicResource Icon.Bell}' Visibility='Collapsed' HorizontalAlignment='Center' VerticalAlignment='Center'/>
    <Image Source='{Binding Icon}' Width='24' Height='24' RenderOptions.BitmapScalingMode='HighQuality'/>
  </Grid>
</Border>";

        public const string IconFallback = @"
<DataTrigger Binding='{Binding Icon}' Value='{x:Null}'><Setter TargetName='Fallback' Property='Visibility' Value='Visible'/></DataTrigger>";

        public const string Chips = @"
<ItemsControl ItemsSource='{Binding Chips}' Focusable='False' Margin='0,4,0,0'>
  <ItemsControl.ItemsPanel><ItemsPanelTemplate><WrapPanel/></ItemsPanelTemplate></ItemsControl.ItemsPanel>
  <ItemsControl.ItemTemplate><DataTemplate><Button Style='{DynamicResource Chip}' Content='{Binding Title}' AutomationProperties.Name='{Binding Title}'/></DataTemplate></ItemsControl.ItemTemplate>
</ItemsControl>";

        static readonly string Layout = ViewFrame.Xaml("Notifications", @"
  <Grid x:Name='Feed' Height='520'><Grid.ColumnDefinitions><ColumnDefinition MaxWidth='960'/></Grid.ColumnDefinitions><DockPanel>
  <TextBlock x:Name='CountText' DockPanel.Dock='Top' Style='{DynamicResource Muted}' Margin='0,0,0,8'/>
  <ListBox x:Name='NotificationList' Style='{DynamicResource List}' AutomationProperties.Name='Notifications'>
    <ListBox.ItemTemplate>
      <DataTemplate>
        <Grid>
          <Grid.ColumnDefinitions><ColumnDefinition Width='Auto'/><ColumnDefinition/></Grid.ColumnDefinitions>" + Tile + @"
          <StackPanel Grid.Column='1'>
            <DockPanel>
              <Button Tag='dismiss' DockPanel.Dock='Right' Style='{DynamicResource IconButton}' Width='28' Height='28' Margin='4,-4,-6,-4' duet:Design.Glyph='{DynamicResource Icon.Close}' ToolTip='Dismiss' AutomationProperties.Name='Dismiss'/>
              <TextBlock DockPanel.Dock='Right' Style='{DynamicResource Caption}' Text='{Binding TimeText}' VerticalAlignment='Center'/>
              <TextBlock Text='{Binding App}' Style='{DynamicResource Caption}' TextTrimming='CharacterEllipsis' TextWrapping='NoWrap' VerticalAlignment='Center'/>
            </DockPanel>
            <TextBlock Text='{Binding Title}' Style='{DynamicResource BodyStrong}' Margin='0,2,0,0' TextTrimming='CharacterEllipsis' TextWrapping='NoWrap'/>
            <TextBlock Text='{Binding Text}' Style='{DynamicResource Muted}' MaxHeight='60' TextTrimming='CharacterEllipsis'/>" + Chips + @"
            <Grid x:Name='ReplyRow' Margin='0,8,0,0' Visibility='Collapsed'>
              <Grid.ColumnDefinitions><ColumnDefinition/><ColumnDefinition Width='Auto'/></Grid.ColumnDefinitions>
              <TextBox Style='{DynamicResource Field}' Tag='{Binding ReplyAction.Title}' MaxLength='2000' Text='{Binding ReplyText, UpdateSourceTrigger=PropertyChanged}' AutomationProperties.Name='Reply'/>
              <Button Grid.Column='1' Tag='reply' Style='{DynamicResource IconButton}' Margin='6,0,0,0' duet:Design.Glyph='{DynamicResource Icon.Send}' ToolTip='Send reply' AutomationProperties.Name='Send reply'/>
            </Grid>
          </StackPanel>
        </Grid>
        <DataTemplate.Triggers>" + IconFallback + @"
          <DataTrigger Binding='{Binding HasReply}' Value='True'><Setter TargetName='ReplyRow' Property='Visibility' Value='Visible'/></DataTrigger>
        </DataTemplate.Triggers>
      </DataTemplate>
    </ListBox.ItemTemplate>
  </ListBox>
  </DockPanel></Grid>", "ClearButton",
            ViewFrame.SwitchRow("NotificationsSwitch", "Show the phone&apos;s notifications on this PC") + @"
  <Expander Style='{DynamicResource Disclosure}' Header='Per app' Margin='0,8,0,8'>
    <StackPanel>
      <TextBlock Style='{DynamicResource Muted}' Text='Off hides an app. Feed lists it here. Banner also shows a Windows pop-up, but only while Notification banners are on in Settings. An app appears here once it sends one.'/>
      <StackPanel x:Name='AppFilters' Margin='0,6,0,0'/>
    </StackPanel>
  </Expander>", "Notifications settings", wide: true);

        readonly NotificationsFeature notifications;
        readonly Dictionary<string, Action> filterRows = new Dictionary<string, Action>();

        public NotificationsView(PhoneLink link, NotificationsFeature notifications) : base(link, new Feature[] { notifications }, Layout)
        {
            this.notifications = notifications;
            Fill(Find<FrameworkElement>("Feed"));
            Toggle("NotificationsSwitch", notifications.Mirror);
            Find<Button>("ClearButton").Content = "Clear all";
            On("ClearButton", notifications.Clear);
            var list = Find<ListBox>("NotificationList");
            list.ItemsSource = notifications.Items;
            list.AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler(Clicked));
            list.AddHandler(UIElement.KeyDownEvent, new KeyEventHandler((s, e) =>
            {
                if (e.Key == Key.Enter && e.OriginalSource is TextBox box && box.DataContext is PhoneNotification notification) notifications.Reply(notification);
            }));
        }

        public override void Render()
        {
            var empty = notifications.Items.Count == 0;
            if (empty) ShowEmpty(Link.Settings.MirrorNotifications ? "Nothing new" : "Off", Link.Settings.MirrorNotifications ? "Notifications from your phone show up here." : "Turn on notifications in the settings above.", "Bell");
            else ShowEmpty(null);
            Text("CountText", notifications.Items.Count + " new");
            Show("ClearButton", !empty);
            foreach (var app in notifications.Apps)
                if (!filterRows.ContainsKey(app.Key)) filterRows[app.Key] = AddFilterRow(app.Key, app.Value);
            foreach (var sync in filterRows.Values) sync();
        }

        void Clicked(object sender, RoutedEventArgs e)
        {
            var button = (FrameworkElement)e.OriginalSource;
            switch (button.DataContext)
            {
                case NotificationAction action:
                    notifications.Run(action);
                    break;
                case PhoneNotification notification when (string)button.Tag == "reply":
                    notifications.Reply(notification);
                    break;
                case PhoneNotification notification:
                    notifications.Dismiss(notification);
                    break;
            }
        }

        Action AddFilterRow(string package, string name)
        {
            var icon = new Image { Width = 20, Height = 20, Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
            var segments = new UniformGrid { Rows = 1 };
            var radios = new[] { Tuple.Create("Off", "off"), Tuple.Create("Feed", "feed"), Tuple.Create("Banner", "banner") }.Select(option =>
            {
                var radio = new RadioButton { Content = option.Item1, GroupName = package, Style = Look("SegmentItem") };
                AutomationProperties.SetName(radio, name + ": " + option.Item1);
                radio.Checked += (s, e) => notifications.SetMode(package, option.Item2);
                segments.Children.Add(radio);
                return Tuple.Create(radio, option.Item2);
            }).ToList();
            var choice = new Border { Style = Look("SegmentGroup"), Child = segments };
            DockPanel.SetDock(choice, Dock.Right);
            Find<StackPanel>("AppFilters").Children.Add(new DockPanel
            {
                Margin = new Thickness(0, 6, 0, 0),
                Children = { choice, icon, new TextBlock { Text = name, Style = Look("Body"), TextWrapping = TextWrapping.NoWrap, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center } }
            });
            return () =>
            {
                icon.Source = notifications.IconOf(package);
                icon.Visibility = icon.Source == null ? Visibility.Hidden : Visibility.Visible;
                foreach (var radio in radios) radio.Item1.IsChecked = notifications.ModeOf(package) == radio.Item2;
            };
        }
    }
}
