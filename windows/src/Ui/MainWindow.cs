using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Duet
{
    sealed partial class MainWindow : Window
    {
        const double Folded = 60;
        const double Narrowest = 204;
        const double Widest = 248;
        const double RoomForWords = 720;

        const string Layout = @"
<Grid x:Name='Shell' Background='{DynamicResource Backdrop}'>
  <Grid.ColumnDefinitions><ColumnDefinition Width='Auto'/><ColumnDefinition/></Grid.ColumnDefinitions>
  <DockPanel x:Name='Rail' Margin='12,18,12,12' MinWidth='60'>
    <Grid x:Name='Who' DockPanel.Dock='Top' Margin='8,0,0,20'>
      <Button x:Name='PhoneButton' Style='{DynamicResource RowButton}' HorizontalContentAlignment='Stretch'>
        <DockPanel>
          <ContentControl x:Name='MarkHost' DockPanel.Dock='Left' Width='38' Height='24' Focusable='False' VerticalAlignment='Center'/>
          <StackPanel x:Name='Names' Margin='10,0,0,0' VerticalAlignment='Center'>
            <TextBlock x:Name='PhoneName' Style='{DynamicResource BodyStrong}' FontWeight='SemiBold' TextTrimming='CharacterEllipsis' TextWrapping='NoWrap' Margin='0,0,32,0'/>
            <ContentControl x:Name='StatusBadge' Style='{DynamicResource Pill}'/>
            <TextBlock x:Name='Facts' Style='{DynamicResource Muted}' TextTrimming='CharacterEllipsis' TextWrapping='NoWrap'/>
          </StackPanel>
        </DockPanel>
      </Button>
      <Button x:Name='LinkButton' Style='{DynamicResource IconButton}' Width='32' Height='32' HorizontalAlignment='Right' VerticalAlignment='Top'/>
    </Grid>
    <RadioButton x:Name='SettingsNav' DockPanel.Dock='Bottom' GroupName='Nav' duet:Design.Glyph='{DynamicResource Icon.Settings}' Content='Settings' AutomationProperties.Name='Settings'/>
    <ScrollViewer Style='{DynamicResource Scroller}'><StackPanel x:Name='Nav' AutomationProperties.Name='Pages'/></ScrollViewer>
  </DockPanel>
  <Border Grid.Column='1' Background='{DynamicResource Background}' CornerRadius='16,0,0,0'>
    <DockPanel>
      <DockPanel x:Name='Header' DockPanel.Dock='Top' Margin='28,16,20,0' MinHeight='40'>
        <StackPanel x:Name='Tools' DockPanel.Dock='Right' Orientation='Horizontal' VerticalAlignment='Center' Margin='16,0,0,0'>
          <Button x:Name='NoticeButton' Style='{DynamicResource Button}' duet:Design.Glyph='{DynamicResource Icon.Download}' VerticalAlignment='Center' Margin='0,0,12,0'/>
          <Button x:Name='SearchButton' Style='{DynamicResource SearchBox}' AutomationProperties.Name='Search'/>
        </StackPanel>
        <Button x:Name='BackButton' DockPanel.Dock='Left' Style='{DynamicResource IconButton}' Margin='0,0,8,0' duet:Design.Glyph='{DynamicResource Icon.Back}' ToolTip='Back to Home' AutomationProperties.Name='Back to Home' Visibility='Collapsed'/>
        <TextBlock x:Name='PageTitle' Style='{DynamicResource Title}' TextTrimming='CharacterEllipsis' TextWrapping='NoWrap' VerticalAlignment='Center' AutomationProperties.HeadingLevel='Level1'/>
      </DockPanel>
      <Border x:Name='ResultBand' DockPanel.Dock='Top' Margin='28,12,28,0' Padding='14,6,6,6' CornerRadius='8' Background='{DynamicResource SurfaceRaised}' Visibility='Collapsed'>
        <DockPanel>
          <Button x:Name='ResultDismiss' DockPanel.Dock='Right' Style='{DynamicResource SubtleButton}' Content='Dismiss' Margin='8,0,0,0'/>
          <TextBlock x:Name='ResultText' Style='{DynamicResource Body}' TextWrapping='Wrap' VerticalAlignment='Center'/>
        </DockPanel>
      </Border>
      <ScrollViewer x:Name='Scroller' Style='{DynamicResource Scroller}' Padding='28,18,20,20'>
        <ContentControl x:Name='PageHost' Focusable='False'/>
      </ScrollViewer>
    </DockPanel>
  </Border>
</Grid>";

        readonly PhoneLink link;
        readonly Features features;
        readonly FrameworkElement root;
        readonly OverviewPage overview;
        readonly Page pair;
        readonly Page settings;
        readonly Dictionary<object, ButtonBase> navigation = new Dictionary<object, ButtonBase>();
        readonly object[] order;
        readonly Dictionary<Page, RailPage> railPages = new Dictionary<Page, RailPage>();
        readonly Dictionary<RailPage, Page> builtPages = new Dictionary<RailPage, Page>();
        readonly Dictionary<Feature, RailPage> featurePages = new Dictionary<Feature, RailPage>();
        readonly CommandPalette palette;
        readonly LinkMark mark = new LinkMark();
        readonly DispatcherTimer settled = new DispatcherTimer { Interval = TimeSpan.FromSeconds(6) };
        string notice;
        double headerRoom;
        Page current;

        public MainWindow(PhoneLink link, Features features)
        {
            this.link = link;
            this.features = features;
            Title = "Duet";
            Width = Math.Min(1240, SystemParameters.WorkArea.Width);
            Height = Math.Min(800, SystemParameters.WorkArea.Height);
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            if (link.Settings.WindowPlacement != null) WindowStartupLocation = WindowStartupLocation.Manual;
            LimitSize();
            using (var stream = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("app.ico"))
                Icon = BitmapFrame.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            Design.Chrome(this);
            root = Design.Parse(Layout);
            root.LayoutTransform = Design.Zoom;
            Content = root;
            Find<ContentControl>("MarkHost").Content = mark;
            AllowDrop = true;
            Drop += (s, e) =>
            {
                if (e.Data.GetData(DataFormats.FileDrop) is string[] files) features.Included.Any(feature => feature.TakeFiles(files));
            };

            foreach (var rail in features.Tabs.Concat(features.PhonePages))
                foreach (var feature in rail.Features) featurePages[feature] = rail;
            overview = new OverviewPage(link, features, featurePages.ContainsKey, feature => Open(featurePages[feature]));
            pair = new PairPage(link);
            pair.Untitle();
            settings = new SettingsPage(link, () => Open(pair), Hosted(feature => feature.CreateSettingsSection()), Hosted(feature => feature.CreateExtension()), features.All.Select(feature => feature.CreateAboutSection()).OfType<Page>().ToArray());
            settings.Untitle();
            var nav = Find<StackPanel>("Nav");
            nav.Children.Add(Navigate(overview, "Home", "Home"));
            foreach (var rail in features.Tabs) nav.Children.Add(Navigate(rail, rail.Title, rail.Glyph));
            nav.Children.Add(Navigate(pair, "Pair a phone", "Plus"));
            foreach (var door in overview.Doors) navigation[door.Key] = door.Value;
            navigation[features.Phone] = Find<Button>("PhoneButton");
            AutomationProperties.SetName(navigation[features.Phone], features.Phone.Title);
            foreach (var rail in features.PhonePages) navigation[rail].Click += (s, e) => Open(rail);
            navigation[settings] = Find<RadioButton>("SettingsNav");
            Find<RadioButton>("SettingsNav").Checked += (s, e) => Open(settings);
            order = new object[] { overview }.Concat(features.Tabs).Concat(new[] { pair }).Concat(features.PhonePages).Concat(new[] { settings }).ToArray();
            On("BackButton", ShowHome);

            root.SizeChanged += (s, e) => Fit(e.NewSize.Width);
            Loaded += (s, e) => current.Arrive();
            Fit(Width / Design.Zoom.ScaleX);
            PreviewKeyDown += Shortcut;
            palette = new CommandPalette(Palette) { Name = "OverlayPalette" };
            Grid.SetColumnSpan(palette, 2);
            Find<Grid>("Shell").Children.Add(palette);
            root.RegisterName(palette.Name, palette);
            var openPalette = new RoutedCommand();
            CommandBindings.Add(new CommandBinding(openPalette, (s, e) => palette.Open()));
            InputBindings.Add(new KeyBinding(openPalette, Key.K, ModifierKeys.Control));
            foreach (var step in new Dictionary<int, Key[]> { [1] = new[] { Key.OemPlus, Key.Add }, [-1] = new[] { Key.OemMinus, Key.Subtract }, [0] = new[] { Key.D0, Key.NumPad0 } })
            {
                var command = new RoutedCommand();
                CommandBindings.Add(new CommandBinding(command, (s, e) => StepInterfaceSize(step.Key)));
                foreach (var key in step.Value) InputBindings.Add(new KeyBinding(command, key, ModifierKeys.Control));
                if (step.Key == 1) InputBindings.Add(new KeyBinding(command, Key.OemPlus, ModifierKeys.Control | ModifierKeys.Shift));
            }
            Design.InterfaceSizeChanged += LimitSize;
            LocationChanged += (s, e) => LimitSize();
            DpiChanged += (s, e) => LimitSize(e.NewDpi);
            Find<Button>("SearchButton").ToolTip = Design.Tip("Search and commands", "Ctrl+K");
            On("SearchButton", palette.Open);
            On("NoticeButton", () =>
            {
                Open(settings);
                ((SettingsPage)settings).ShowAbout();
            });
            On("ResultDismiss", ClearResults);
            settled.Tick += (s, e) => ClearResults();
            On("LinkButton", () =>
            {
                if (link.State == LinkState.Disconnected) link.Reconnect();
                else link.Disconnect();
            });
            link.Changed += Render;
            foreach (var feature in features.All) feature.Changed += Render;
            var openRequests = featurePages.Keys.ToDictionary(feature => feature, feature => (Action)(() => Open(featurePages[feature])));
            foreach (var request in openRequests) request.Key.OpenRequested += request.Value;
            link.Paired += ShowHome;
            Closing += (s, e) =>
            {
                if (IsLoaded) SavePlacement(CurrentPlacement());
            };
            Closed += (s, e) =>
            {
                Design.InterfaceSizeChanged -= LimitSize;
                link.Changed -= Render;
                foreach (var feature in features.All) feature.Changed -= Render;
                foreach (var request in openRequests) request.Key.OpenRequested -= request.Value;
                link.Paired -= ShowHome;
                current?.Detach();
                settled.Stop();
            };
            Open(link.Phone == null ? pair : overview);
            Render();
        }

        T Find<T>(string name) where T : class => root.FindName(name) as T;

        void On(string button, Action action) => Find<Button>(button).Click += (s, e) => action();

        internal IEnumerable<ButtonBase> Ways => order.Select(destination => navigation[destination]);

        internal static bool Leads(ButtonBase way) => way.Visibility == Visibility.Visible && way.IsEnabled;

        void ClearResults()
        {
            settled.Stop();
            foreach (var feature in Shown()) feature.ClearResult();
        }

        Tuple<Feature, Page>[] Hosted(Func<Feature, FrameworkElement> create) =>
            features.All.Select(feature => Tuple.Create(feature, create(feature) as Page)).Where(hosted => hosted.Item2 != null).ToArray();

        bool Offered(RailPage rail) => rail.Features.Any(feature => feature.Included && feature.Offered);

        void StepInterfaceSize(int step)
        {
            var sizes = Design.InterfaceSizes;
            link.Settings.UseInterfaceSize(step == 0 ? 100 : sizes[Math.Max(0, Math.Min(sizes.Length - 1, Array.IndexOf(sizes, Design.InterfaceSize) + step))]);
        }

        internal void Fit(double width)
        {
            var folded = width < 900;
            var compact = width < 760;
            var rail = folded ? Folded : Math.Max(Narrowest, Math.Min(Widest, width * 0.2));
            var column = Find<DockPanel>("Rail");
            column.MinWidth = folded ? Folded : Narrowest;
            column.Width = rail;
            column.Margin = new Thickness(folded ? 6 : 12, 18, folded ? 6 : 12, 12);
            Find<UIElement>("Names").Visibility = folded ? Visibility.Collapsed : Visibility.Visible;
            Find<Grid>("Who").Margin = new Thickness(folded ? 11 : 8, 0, folded ? 11 : 0, 20);
            foreach (var item in navigation.Values.OfType<RadioButton>()) item.Style = (Style)root.FindResource(folded ? "RailItem" : "NavItem");
            var side = compact ? 16 : 28;
            var words = width - rail >= RoomForWords;
            Find<Button>("SearchButton").Content = words ? "Search" : null;
            Find<Button>("SearchButton").Tag = words ? "Ctrl+K" : null;
            Find<Button>("SearchButton").MinWidth = words ? 240 : 0;
            Find<ScrollViewer>("Scroller").Padding = new Thickness(side, 18, compact ? 12 : 20, compact ? 16 : 20);
            Find<Border>("ResultBand").Margin = new Thickness(side, 12, side, 0);
            Find<DockPanel>("Header").Margin = new Thickness(side, 16, compact ? 12 : 20, 0);
            headerRoom = width - rail - column.Margin.Left - column.Margin.Right - side - (compact ? 12 : 20);
            if (current != null) Render();
        }

        static bool Matches(string text, string query) => text.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;

        PaletteEntry ViewEntry(object destination, string shortcut) => new PaletteEntry(AutomationProperties.GetName(navigation[destination]), shortcut, (Geometry)Design.Shared["Icon." + (destination == overview ? "Home" : destination == pair ? "Plus" : destination == settings ? "Settings" : ((RailPage)destination).Glyph)], () => Open(destination));

        List<object> Destinations() => order.Where(destination => destination != settings && Leads(navigation[destination])).ToList();

        IEnumerable<Tuple<string, PaletteEntry>> Palette(string query)
        {
            var views = Destinations().Select((destination, index) => ViewEntry(destination, index < 9 ? "Ctrl+" + (index + 1) : "")).Concat(new[] { ViewEntry(settings, "Ctrl+,"), new PaletteEntry("About", "", (Geometry)Design.Shared["Icon.Info"], () =>
            {
                Open(settings);
                ((SettingsPage)settings).ShowAbout();
            }) });
            foreach (var view in views.Where(view => Matches(view.Title, query))) yield return Tuple.Create("Views", view);
            if (link.IsConnected)
                foreach (var feature in features.Included)
                    foreach (var action in new[] { feature.MainAction, feature.Quick }.Where(action => action != null && Matches(action.Label, query)).GroupBy(action => action.Label).Select(group => group.First()))
                        yield return Tuple.Create("Actions", new PaletteEntry(action.Label, feature.Title ?? "", (Geometry)Design.Shared["Icon." + feature.Glyph], action.Run));
            if (query.Length == 0) yield break;
            foreach (var feature in features.Included)
                foreach (var found in feature.Search(query).Take(8)) yield return Tuple.Create(feature.Title ?? feature.Id, found);
        }

        void Shortcut(object sender, KeyEventArgs e)
        {
            if (Keyboard.Modifiers != ModifierKeys.Control || palette.IsOpen) return;
            var items = Destinations();
            var index = e.Key >= Key.D1 && e.Key <= Key.D9 ? e.Key - Key.D1 : -1;
            if (e.Key == Key.OemComma) Open(settings);
            else if (index >= 0 && index < items.Count) Open(items[index]);
            else return;
            e.Handled = true;
        }

        RadioButton Navigate(object destination, string label, string glyph)
        {
            var item = new RadioButton { Content = label, GroupName = "Nav", Margin = new Thickness(0, 0, 0, 2) };
            Design.SetGlyph(item, (Geometry)Design.Shared["Icon." + glyph]);
            AutomationProperties.SetName(item, label);
            item.Checked += (s, e) => Open(destination);
            navigation[destination] = item;
            return item;
        }

        void ShowHome() => Open(overview);

        public void ShowSettings() => Open(settings);

        public void OfferInvite(string link)
        {
            Open(settings);
            ((SettingsPage)settings).OfferInvite(link);
        }

        void Open(object destination)
        {
            foreach (var item in navigation) if (item.Value is RadioButton radio) radio.IsChecked = item.Key == destination;
            var page = destination as Page ?? Built((RailPage)destination);
            if (current == page) return;
            if (current != null)
            {
                current.Refreshed -= FitHeader;
                current.PlaceStrip(null);
                current.Detach();
            }
            current = page;
            current.Refreshed += FitHeader;
            Find<TextBlock>("PageTitle").Text = destination == pair && link.Phone != null ? "Pair a different phone" : AutomationProperties.GetName(navigation[destination]);
            Show("BackButton", !(navigation[destination] is RadioButton));
            Find<ContentControl>("PageHost").Content = page;
            Find<ScrollViewer>("Scroller").ScrollToTop();
            page.Attach();
            Render();
            if (IsLoaded) page.Arrive();
        }

        void Show(string name, bool visible) => Find<UIElement>(name).Visibility = visible ? Visibility.Visible : Visibility.Collapsed;

        void FitHeader()
        {
            var tools = Find<StackPanel>("Tools");
            var noticeButton = Find<Button>("NoticeButton");
            var parts = new FrameworkElement[] { Find<Button>("BackButton"), Find<TextBlock>("PageTitle"), noticeButton, Find<Button>("SearchButton") };
            double Spare()
            {
                Remeasure(noticeButton);
                foreach (var part in parts) part.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                return headerRoom - 40 - parts.Sum(part => part.DesiredSize.Width);
            }
            noticeButton.Content = notice;
            if (Spare() < 0) noticeButton.Content = null;
            noticeButton.ToolTip = noticeButton.Content == null ? notice : null;
            current.PlaceStrip(Spare() >= current.StripWidth ? tools : null);
        }

        static void Remeasure(DependencyObject part)
        {
            (part as UIElement)?.InvalidateMeasure();
            for (var child = 0; child < VisualTreeHelper.GetChildrenCount(part); child++) Remeasure(VisualTreeHelper.GetChild(part, child));
        }

        Page Built(RailPage rail)
        {
            if (!builtPages.TryGetValue(rail, out var page))
            {
                page = rail.Create();
                page.Untitle();
                builtPages[rail] = page;
                railPages[page] = rail;
            }
            return page;
        }

        IEnumerable<Feature> Shown() => (railPages.TryGetValue(current ?? overview, out var rail) ? rail.Features : current == overview ? features.PhonePages.SelectMany(page => page.Features) : Enumerable.Empty<Feature>()).Where(feature => feature.Included);

        void Render()
        {
            var phone = link.Phone;
            if (phone == null && current != pair && current != settings)
            {
                Open(pair);
                return;
            }
            if (railPages.TryGetValue(current ?? overview, out var open) && !Offered(open))
            {
                Open(overview);
                return;
            }
            foreach (var entry in navigation.Where(entry => entry.Key != settings && entry.Key != features.Phone))
                entry.Value.Visibility = entry.Key == pair ? (phone == null || current == pair ? Visibility.Visible : Visibility.Collapsed)
                    : phone == null || (entry.Key is RailPage rail && !Offered(rail)) ? Visibility.Collapsed : Visibility.Visible;
            navigation[features.Phone].IsEnabled = phone != null && Offered(features.Phone);
            Find<TextBlock>("PhoneName").Text = phone?.Name ?? "Duet";
            mark.Show(link.State == LinkState.Connected && !link.Switching, LinkText.Tone(link) == "Warning");
            var badge = Find<ContentControl>("StatusBadge");
            var state = link.State;
            var busy = LinkText.Tone(link) == "Warning";
            Design.Breathe(badge, busy);
            if (!busy && !Equals(badge.Content, LinkText.State(link))) Design.Settle(badge);
            badge.Content = LinkText.State(link);
            badge.ToolTip = badge.Content;
            badge.SetResourceReference(ForegroundProperty, LinkText.Tone(link));
            var facts = Find<TextBlock>("Facts");
            facts.Text = phone == null ? "" : string.Join(" · ", features.Included.Where(feature => feature.Title == null).Select(feature => feature.Status).Where(part => !string.IsNullOrEmpty(part)));
            facts.ToolTip = facts.Text;
            facts.Visibility = facts.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
            var items = Destinations();
            for (var index = 0; index < items.Count; index++) navigation[items[index]].ToolTip = Design.Tip(AutomationProperties.GetName(navigation[items[index]]), index < 9 ? "Ctrl+" + (index + 1) : null);
            navigation[settings].ToolTip = Design.Tip("Settings", "Ctrl+,");
            foreach (var rail in navigation.Keys.OfType<RailPage>())
            {
                var attention = rail.Features.Where(feature => feature.Included).Sum(feature => feature.Attention);
                Design.SetBadge(navigation[rail], attention == 0 ? null : attention > 99 ? "99+" : attention.ToString());
            }
            var shown = Shown().FirstOrDefault(feature => feature.ResultLine != null);
            Design.Reveal(Find<Border>("ResultBand"), shown?.ResultLine != null);
            if (Find<TextBlock>("ResultText").Text != (shown?.ResultLine ?? "") || shown?.ResultFailed == true) settled.Stop();
            Find<TextBlock>("ResultText").Text = shown?.ResultLine ?? "";
            settled.IsEnabled = shown?.ResultLine != null && !shown.ResultFailed && !shown.ResultLine.Contains("…");
            Find<TextBlock>("ResultText").SetResourceReference(TextBlock.ForegroundProperty, shown?.ResultFailed == true ? "Danger" : "Text");
            notice = features.Included.Select(feature => feature.Notice).FirstOrDefault(text => text != null);
            Design.Reveal(Find<Button>("NoticeButton"), notice != null);
            FitHeader();
            var button = Find<Button>("LinkButton");
            var label = state == LinkState.Disconnected ? "Connect" : state == LinkState.Connected ? "Disconnect" : "Cancel";
            button.ToolTip = label;
            AutomationProperties.SetName(button, label);
            Design.SetGlyph(button, (Geometry)Design.Shared["Icon." + (state == LinkState.Disconnected ? "Link" : state == LinkState.Connected ? "Power" : "Close")]);
            Design.Reveal(button, phone != null && state != LinkState.Pairing && current != pair && Find<UIElement>("Names").Visibility == Visibility.Visible);
        }
    }
}
