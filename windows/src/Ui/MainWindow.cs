using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Duet
{
    sealed class MainWindow : Window
    {
        const string Layout = @"
<Grid x:Name='Shell' Background='{StaticResource Paper}'>
  <Grid.RowDefinitions><RowDefinition Height='Auto'/><RowDefinition/></Grid.RowDefinitions>
  <Grid.ColumnDefinitions><ColumnDefinition Width='208'/><ColumnDefinition/></Grid.ColumnDefinitions>
  <DockPanel Grid.ColumnSpan='2' Margin='28,20,28,16'>
    <Button x:Name='LinkButton' DockPanel.Dock='Right' Style='{StaticResource Quiet}' VerticalAlignment='Center' Margin='16,0,0,0'/>
    <Button x:Name='NoticeButton' DockPanel.Dock='Right' Style='{StaticResource Quiet}' VerticalAlignment='Center' Margin='16,0,0,0'/>
    <Image x:Name='HeaderMark' Width='32' Height='32' Margin='0,0,14,0' VerticalAlignment='Center'/>
    <StackPanel VerticalAlignment='Center'>
      <TextBlock x:Name='PhoneName' FontSize='18' FontWeight='SemiBold' TextTrimming='CharacterEllipsis'/>
      <WrapPanel Margin='0,6,0,0'>
        <ContentControl x:Name='StatusBadge' Style='{StaticResource Badge}' Margin='0,0,12,0'/>
        <TextBlock x:Name='Facts' Style='{StaticResource Small}' VerticalAlignment='Center'/>
      </WrapPanel>
    </StackPanel>
  </DockPanel>
  <DockPanel Grid.Row='1' Margin='16,8,8,20'>
    <RadioButton x:Name='AboutNav' DockPanel.Dock='Bottom' GroupName='Nav' Style='{StaticResource Nav}' Content='About'/>
    <RadioButton x:Name='SettingsNav' DockPanel.Dock='Bottom' GroupName='Nav' Style='{StaticResource Nav}' Content='Settings'/>
    <StackPanel x:Name='Nav' AutomationProperties.Name='Pages'/>
  </DockPanel>
  <ScrollViewer x:Name='Scroller' Grid.Row='1' Grid.Column='1' VerticalScrollBarVisibility='Auto' Focusable='False' Padding='16,8,32,24'>
    <ContentControl x:Name='PageHost' MaxWidth='720' Focusable='False'/>
  </ScrollViewer>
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
            Width = 920;
            Height = 680;
            MinWidth = 680;
            MinHeight = 520;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            using (var stream = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("app.ico"))
                Icon = BitmapFrame.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            root = GraphiteXaml.Parse(Layout);
            Content = root;
            Background = (Brush)root.FindResource("Paper");
            using (var stream = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("app.ico"))
                Find<Image>("HeaderMark").Source = new IconBitmapDecoder(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames.OrderByDescending(f => f.PixelWidth).First();
            AllowDrop = true;
            Drop += (s, e) =>
            {
                if (e.Data.GetData(DataFormats.FileDrop) is string[] files) features.All.Any(feature => feature.TakeFiles(files));
            };
            SourceInitialized += (s, e) =>
            {
                var dark = SystemParameters.HighContrast ? 0 : 1;
                DwmSetWindowAttribute(new WindowInteropHelper(this).Handle, 20, ref dark, sizeof(int));
            };

            foreach (var feature in features.All)
            {
                if (feature.CreateView() is Page page) featurePages[feature] = page;
            }
            overview = new OverviewPage(link, features.All, featurePages.ContainsKey, feature => Open(featurePages[feature]));
            pair = new PairPage(link);
            settings = new SettingsPage(link, () => Open(pair), features.All.Select(feature => feature.CreateSettingsSection()).OfType<Page>().ToArray(), features.All.Select(feature => feature.CreateExtension()).OfType<Page>().ToArray());
            var nav = Find<StackPanel>("Nav");
            Navigate(overview, "Overview", nav);
            Navigate(pair, "Add a phone", nav);
            nav.Children.Add(new Border { Height = 12 });
            foreach (var page in featurePages) Navigate(page.Value, page.Key.Title, nav);
            navigation[settings] = Find<RadioButton>("SettingsNav");
            navigation[settings].Checked += (s, e) => Open(settings);
            about = new AboutPage(link, features.All.Select(feature => feature.CreateAboutSection()).OfType<Page>().ToArray());
            navigation[about] = Find<RadioButton>("AboutNav");
            navigation[about].Checked += (s, e) => Open(about);

            Find<Button>("NoticeButton").Click += (s, e) => Open(about);
            Find<Button>("LinkButton").Click += (s, e) =>
            {
                if (link.State == LinkState.Disconnected) link.Reconnect();
                else link.Disconnect();
            };
            link.Changed += Render;
            foreach (var feature in features.All) feature.Changed += Render;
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

        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

        T Find<T>(string name) where T : class => root.FindName(name) as T;

        void Navigate(Page page, string label, Panel nav)
        {
            var item = new RadioButton { Content = label, GroupName = "Nav", Style = (Style)root.FindResource("Nav") };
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
            badge.Foreground = (Brush)root.FindResource(LinkText.Tone(link));
            Find<TextBlock>("Facts").Text = phone == null ? "" : string.Join(" · ", new[] { phone.Model == phone.Name ? null : phone.Model, link.AndroidVersion == null ? null : "Android " + link.AndroidVersion }
                .Concat(features.All.Where(feature => feature.Title == null).Select(feature => feature.Status))
                .Where(part => !string.IsNullOrEmpty(part)));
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
