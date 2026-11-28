using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Duet
{
    partial class Settings
    {
        public bool RailCollapsed;
    }

    sealed class MainWindow : Window
    {
        const string Layout = @"
<Grid x:Name='Shell' Background='{DynamicResource Backdrop}'>
  <Grid.ColumnDefinitions><ColumnDefinition Width='Auto'/><ColumnDefinition/></Grid.ColumnDefinitions>
  <DockPanel x:Name='Rail' Margin='12,16,8,16' MinWidth='60'>
    <StackPanel DockPanel.Dock='Top' Orientation='Horizontal' Margin='4,0,0,18'>
      <ToggleButton x:Name='RailToggle' Style='{DynamicResource IconButton}' duet:Design.Glyph='{DynamicResource Icon.Menu}' ToolTip='Collapse or expand the menu' AutomationProperties.Name='Menu'/>
      <Image x:Name='HeaderMark' Width='22' Height='22' Margin='10,0,8,0' VerticalAlignment='Center' Visibility='{DynamicResource RailLabels}'/>
      <TextBlock Text='Duet' Style='{DynamicResource Headline}' VerticalAlignment='Center' Visibility='{DynamicResource RailLabels}'/>
    </StackPanel>
    <RadioButton x:Name='AboutNav' DockPanel.Dock='Bottom' GroupName='Nav' Style='{DynamicResource RailItem}' duet:Design.Glyph='{DynamicResource Icon.Info}' Content='About' ToolTip='About'/>
    <RadioButton x:Name='SettingsNav' DockPanel.Dock='Bottom' GroupName='Nav' Style='{DynamicResource RailItem}' duet:Design.Glyph='{DynamicResource Icon.Settings}' Content='Settings' ToolTip='Settings'/>
    <ScrollViewer Style='{DynamicResource Scroller}'><StackPanel x:Name='Nav' AutomationProperties.Name='Pages'/></ScrollViewer>
  </DockPanel>
  <Border Grid.Column='1' Background='{DynamicResource Background}' CornerRadius='16,0,0,0'>
    <DockPanel>
      <DockPanel DockPanel.Dock='Top' Margin='32,22,28,8'>
        <Button x:Name='LinkButton' DockPanel.Dock='Right' Style='{DynamicResource SubtleButton}' VerticalAlignment='Center' Margin='8,0,0,0'/>
        <Button x:Name='NoticeButton' DockPanel.Dock='Right' Style='{DynamicResource AccentButton}' duet:Design.Glyph='{DynamicResource Icon.Download}' VerticalAlignment='Center' Margin='8,0,0,0'/>
        <StackPanel VerticalAlignment='Center'>
          <TextBlock x:Name='PhoneName' Style='{DynamicResource Headline}' TextTrimming='CharacterEllipsis' TextWrapping='NoWrap'/>
          <WrapPanel Margin='0,4,0,0'>
            <ContentControl x:Name='StatusBadge' Style='{DynamicResource Pill}' Margin='0,0,10,0'/>
            <TextBlock x:Name='Facts' Style='{DynamicResource Muted}' VerticalAlignment='Center'/>
          </WrapPanel>
        </StackPanel>
      </DockPanel>
      <Border x:Name='ResultBand' DockPanel.Dock='Top' Margin='32,0,28,0' Padding='14,6,6,6' CornerRadius='8' Background='{DynamicResource SurfaceRaised}' Visibility='Collapsed'>
        <DockPanel>
          <Button x:Name='ResultDismiss' DockPanel.Dock='Right' Style='{DynamicResource SubtleButton}' Content='Dismiss' Margin='8,0,0,0'/>
          <TextBlock x:Name='ResultText' Style='{DynamicResource Body}' TextWrapping='Wrap' VerticalAlignment='Center'/>
        </DockPanel>
      </Border>
      <ScrollViewer x:Name='Scroller' Style='{DynamicResource Scroller}' Padding='32,12,28,28'>
        <ContentControl x:Name='PageHost' MaxWidth='1040' Focusable='False'/>
      </ScrollViewer>
    </DockPanel>
  </Border>
</Grid>";

        readonly PhoneLink link;
        readonly Features features;
        readonly FrameworkElement root;
        readonly Page overview;
        readonly Page pair;
        readonly Page settings;
        readonly Page about;
        readonly Dictionary<Page, RadioButton> navigation = new Dictionary<Page, RadioButton>();
        readonly Dictionary<Feature, Page> featurePages = new Dictionary<Feature, Page>();
        Page current;

        public MainWindow(PhoneLink link, Features features)
        {
            this.link = link;
            this.features = features;
            Title = "Duet";
            Width = Math.Min(1080, SystemParameters.WorkArea.Width);
            Height = Math.Min(720, SystemParameters.WorkArea.Height);
            MinWidth = Math.Min(560, Width);
            MinHeight = Math.Min(480, Height);
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            using (var stream = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("app.ico"))
                Icon = BitmapFrame.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            Design.Chrome(this);
            Resources["RailLabels"] = link.Settings.RailCollapsed ? Visibility.Collapsed : Visibility.Visible;
            root = Design.Parse(Layout);
            Content = root;
            using (var stream = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("app.ico"))
                Find<Image>("HeaderMark").Source = new IconBitmapDecoder(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames.OrderByDescending(f => f.PixelWidth).First();
            AllowDrop = true;
            Drop += (s, e) =>
            {
                if (e.Data.GetData(DataFormats.FileDrop) is string[] files) features.All.Any(feature => feature.TakeFiles(files));
            };

            foreach (var feature in features.All)
            {
                if (feature.CreateView() is Page page) featurePages[feature] = page;
            }
            overview = new OverviewPage(link, features.All, featurePages.ContainsKey, feature => Open(featurePages[feature]));
            pair = new PairPage(link);
            settings = new SettingsPage(link, () => Open(pair), features.All.Select(feature => feature.CreateSettingsSection()).OfType<Page>().ToArray(), features.All.Select(feature => feature.CreateExtension()).OfType<Page>().ToArray());
            var nav = Find<StackPanel>("Nav");
            Navigate(overview, "Overview", "Dashboard", nav);
            Navigate(pair, "Add a phone", "Plus", nav);
            nav.Children.Add(new Border { Height = 12 });
            foreach (var page in featurePages) Navigate(page.Value, page.Key.Title, page.Key.Glyph, nav);
            navigation[settings] = Find<RadioButton>("SettingsNav");
            navigation[settings].Checked += (s, e) => Open(settings);
            about = new AboutPage(link, features.All.Select(feature => feature.CreateAboutSection()).OfType<Page>().ToArray());
            navigation[about] = Find<RadioButton>("AboutNav");
            navigation[about].Checked += (s, e) => Open(about);

            var railToggle = Find<ToggleButton>("RailToggle");
            railToggle.IsChecked = !link.Settings.RailCollapsed;
            railToggle.Click += (s, e) =>
            {
                link.Settings.RailCollapsed = railToggle.IsChecked != true;
                link.Settings.Save();
                Resources["RailLabels"] = link.Settings.RailCollapsed ? Visibility.Collapsed : Visibility.Visible;
            };
            SizeChanged += (s, e) => Resources["RailLabels"] = link.Settings.RailCollapsed || e.NewSize.Width < 760 ? Visibility.Collapsed : Visibility.Visible;
            Find<Button>("NoticeButton").Click += (s, e) => Open(about);
            Find<Button>("ResultDismiss").Click += (s, e) => featurePages.FirstOrDefault(entry => entry.Value == current).Key?.ClearResult();
            Find<Button>("LinkButton").Click += (s, e) =>
            {
                if (link.State == LinkState.Disconnected) link.Reconnect();
                else link.Disconnect();
            };
            link.Changed += Render;
            foreach (var feature in features.All) feature.Changed += Render;
            foreach (var feature in featurePages.Keys) feature.OpenRequested += () => Open(featurePages[feature]);
            link.Paired += ShowOverview;
            Closed += (s, e) =>
            {
                link.Changed -= Render;
                foreach (var feature in features.All) feature.Changed -= Render;
                link.Paired -= ShowOverview;
                current?.Detach();
            };
            Open(link.Phone == null ? pair : overview);
            Render();
        }

        T Find<T>(string name) where T : class => root.FindName(name) as T;

        void Navigate(Page page, string label, string glyph, Panel nav)
        {
            var item = new RadioButton { Content = label, GroupName = "Nav", Style = (Style)root.FindResource("RailItem"), ToolTip = label };
            Design.SetGlyph(item, (Geometry)Design.Shared["Icon." + glyph]);
            item.Checked += (s, e) => Open(page);
            navigation[page] = item;
            nav.Children.Add(item);
        }

        void ShowOverview() => Open(overview);

        void Open(Page page)
        {
            navigation[page].IsChecked = true;
            if (current == page) return;
            current?.Detach();
            current = page;
            Find<ContentControl>("PageHost").Content = page;
            Find<ScrollViewer>("Scroller").ScrollToTop();
            page.Attach();
            Render();
        }

        void Render()
        {
            var phone = link.Phone;
            if (phone == null && current != pair && current != settings && current != about)
            {
                Open(pair);
                return;
            }
            foreach (var entry in navigation.Where(entry => entry.Key != settings && entry.Key != about))
                entry.Value.Visibility = entry.Key == pair ? (phone == null || current == pair ? Visibility.Visible : Visibility.Collapsed) : phone == null ? Visibility.Collapsed : Visibility.Visible;
            Find<TextBlock>("PhoneName").Text = phone?.Name ?? "Duet";
            var badge = Find<ContentControl>("StatusBadge");
            var state = link.State;
            badge.Content = LinkText.State(link);
            badge.SetResourceReference(ForegroundProperty, LinkText.Tone(link));
            Find<TextBlock>("Facts").Text = phone == null ? "" : string.Join(" · ", new[] { phone.Model == phone.Name ? null : phone.Model, link.AndroidVersion == null ? null : "Android " + link.AndroidVersion }
                .Concat(features.All.Where(feature => feature.Title == null).Select(feature => feature.Status))
                .Where(part => !string.IsNullOrEmpty(part)));
            foreach (var entry in featurePages) Design.SetBadge(navigation[entry.Value], entry.Key.Attention == 0 ? null : entry.Key.Attention > 99 ? "99+" : entry.Key.Attention.ToString());
            var shown = featurePages.FirstOrDefault(entry => entry.Value == current).Key;
            Find<Border>("ResultBand").Visibility = shown?.ResultLine == null ? Visibility.Collapsed : Visibility.Visible;
            Find<TextBlock>("ResultText").Text = shown?.ResultLine;
            Find<TextBlock>("ResultText").SetResourceReference(TextBlock.ForegroundProperty, shown?.ResultFailed == true ? "Danger" : "Text");
            var notice = features.All.Select(feature => feature.Notice).FirstOrDefault(text => text != null);
            var noticeButton = Find<Button>("NoticeButton");
            noticeButton.Content = notice;
            noticeButton.Visibility = notice == null ? Visibility.Collapsed : Visibility.Visible;
            var button = Find<Button>("LinkButton");
            button.Visibility = phone == null || state == LinkState.Pairing ? Visibility.Collapsed : Visibility.Visible;
            button.Content = state == LinkState.Disconnected ? "Connect" : "Disconnect";
        }
    }
}
