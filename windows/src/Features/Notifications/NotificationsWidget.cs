using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace Duet
{
    sealed class NotificationsWidget : Page
    {
        const string Layout = @"
<Grid ClipToBounds='True'>
  <ContentControl x:Name='NoNotifications' Style='{DynamicResource Empty}'/>
  <ItemsControl x:Name='RecentList' Focusable='False' Cursor='Hand' Background='Transparent' AutomationProperties.Name='Latest notifications'>
    <ItemsControl.ItemTemplate>
      <DataTemplate>
        <Grid Margin='0,0,0,10' Background='Transparent'>
          <Grid.ColumnDefinitions><ColumnDefinition Width='Auto'/><ColumnDefinition/></Grid.ColumnDefinitions>" + NotificationsView.Tile + @"
          <StackPanel Grid.Column='1'>
            <TextBlock Text='{Binding Title}' Style='{DynamicResource BodyStrong}' TextTrimming='CharacterEllipsis' TextWrapping='NoWrap'/>
            <TextBlock Text='{Binding Text}' Style='{DynamicResource Muted}' MaxHeight='38' TextTrimming='CharacterEllipsis'/>" + NotificationsView.Chips + @"
            <Button x:Name='ReplyChip' Style='{DynamicResource Chip}' Visibility='Collapsed' HorizontalAlignment='Left' duet:Design.Glyph='{DynamicResource Icon.Reply}' Content='Reply' Margin='0,4,0,0' AutomationProperties.Name='Reply'/>
          </StackPanel>
        </Grid>
        <DataTemplate.Triggers>" + NotificationsView.IconFallback + @"
          <DataTrigger Binding='{Binding HasReply}' Value='True'><Setter TargetName='ReplyChip' Property='Visibility' Value='Visible'/></DataTrigger>
        </DataTemplate.Triggers>
      </DataTemplate>
    </ItemsControl.ItemTemplate>
  </ItemsControl>
</Grid>";

        readonly NotificationsFeature notifications;
        readonly ObservableCollection<PhoneNotification> latest = new ObservableCollection<PhoneNotification>();

        public NotificationsWidget(PhoneLink link, NotificationsFeature notifications) : base(link, new Feature[] { notifications }, Layout)
        {
            this.notifications = notifications;
            var list = Find<ItemsControl>("RecentList");
            list.ItemsSource = latest;
            list.AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler((s, e) =>
            {
                if (((FrameworkElement)e.OriginalSource).DataContext is NotificationAction action) notifications.Run(action);
                else notifications.RequestOpen();
            }));
            list.MouseLeftButtonUp += (s, e) => notifications.RequestOpen();
        }

        public override void Render()
        {
            var recent = notifications.Items.Take(3).ToList();
            if (!recent.SequenceEqual(latest))
            {
                latest.Clear();
                foreach (var notification in recent) latest.Add(notification);
            }
            Show("NoNotifications", latest.Count == 0);
            Find<ContentControl>("NoNotifications").Content = Link.Settings.MirrorNotifications ? "Nothing new" : "Off";
        }
    }
}
