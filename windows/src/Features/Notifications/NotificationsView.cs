using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Duet
{
    sealed class NotificationsView : Page
    {
        const string Layout = @"
<StackPanel>
  <TextBlock Style='{StaticResource PageTitle}' Text='Notifications'/>
  <TextBlock Style='{StaticResource Lead}' Text='Your phone&apos;s notifications, shown on this PC as they arrive.'/>
  <Border Style='{StaticResource Card}'>
    <ToggleButton x:Name='NotificationsSwitch' Style='{StaticResource ToggleRow}' Margin='0' Content='Show phone notifications on this PC'
                  Tag='Each new one also appears as a Windows alert. Duet keeps the last 30.'/>
  </Border>
  <Border Style='{StaticResource Card}'>
    <StackPanel>
      <DockPanel>
        <Button x:Name='ClearButton' DockPanel.Dock='Right' Style='{StaticResource Quiet}' Content='Clear all' Margin='0,-8,-12,0'/>
        <TextBlock Style='{StaticResource CardTitle}' Text='Recent'/>
      </DockPanel>
      <ContentControl x:Name='NoNotifications' Style='{StaticResource Empty}'/>
      <StackPanel x:Name='NotificationList' Margin='0,8,0,0'/>
    </StackPanel>
  </Border>
</StackPanel>";

        readonly NotificationsFeature notifications;

        public NotificationsView(PhoneLink link, NotificationsFeature notifications) : base(link, new Feature[] { notifications }, Layout)
        {
            this.notifications = notifications;
            var settings = link.Settings;
            Toggle("NotificationsSwitch", settings.MirrorNotifications, on =>
            {
                settings.MirrorNotifications = on;
                settings.Save();
                Render();
            });
            On("ClearButton", notifications.Clear);
        }

        public override void Render()
        {
            var list = Find<StackPanel>("NotificationList");
            list.Children.Clear();
            foreach (var notification in notifications.Items) list.Children.Add(Row(notification));
            var empty = notifications.Items.Count == 0;
            Show("NoNotifications", empty);
            Show("ClearButton", !empty);
            var placeholder = Find<ContentControl>("NoNotifications");
            placeholder.Content = Link.Settings.MirrorNotifications ? "Nothing new" : "Showing notifications is off";
            placeholder.Tag = Link.Settings.MirrorNotifications ? "Notifications from your phone show up here." : "Turn it on above to see your phone's notifications here.";
        }

        UIElement Row(PhoneNotification notification)
        {
            var panel = new StackPanel { Margin = new Thickness(0, 8, 0, 8) };
            var top = new DockPanel();
            var time = new TextBlock { Text = notification.Time.ToString(notification.Time.Date == DateTime.Today ? "HH:mm" : "d MMM"), Style = Look("Eyebrow"), VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(time, Dock.Right);
            top.Children.Add(time);
            top.Children.Add(new TextBlock { Text = notification.App, FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = Token("Muted"), TextTrimming = TextTrimming.CharacterEllipsis });
            panel.Children.Add(top);
            if (notification.Title.Length > 0) panel.Children.Add(new TextBlock { Text = notification.Title, Style = Look("CardTitle"), Margin = new Thickness(0, 2, 0, 0) });
            if (notification.Text.Length > 0) panel.Children.Add(new TextBlock { Text = notification.Text, Style = Look("Small"), MaxHeight = 60, TextTrimming = TextTrimming.CharacterEllipsis });
            return panel;
        }
    }
}
