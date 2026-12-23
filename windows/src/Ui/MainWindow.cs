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

namespace Duet
{
    sealed partial class MainWindow : Window
    {
        enum TabLook { Words, Icons, Tight }

        const double Folded = 60;
        const double Narrowest = 204;
        const double Widest = 340;
        const double AroundPhone = 222;

        const string Layout = @"
<Grid x:Name='Shell' Background='{DynamicResource Backdrop}'>
  <Grid.ColumnDefinitions><ColumnDefinition Width='Auto'/><ColumnDefinition/></Grid.ColumnDefinitions>
  <DockPanel x:Name='Rail' Margin='16,18,16,16' MinWidth='60' LastChildFill='False'>
    <DockPanel x:Name='Who' DockPanel.Dock='Top' Margin='0,0,0,16'>
      <ContentControl x:Name='MarkHost' DockPanel.Dock='Left' Width='38' Height='24' Focusable='False' VerticalAlignment='Center'/>
      <Button x:Name='LinkButton' DockPanel.Dock='Right' Style='{DynamicResource IconButton}' Margin='4,0,0,0'/>
      <StackPanel x:Name='Names' Margin='8,0,0,0' VerticalAlignment='Center'>
        <TextBlock x:Name='PhoneName' Style='{DynamicResource BodyStrong}' FontWeight='SemiBold' TextTrimming='CharacterEllipsis' TextWrapping='NoWrap'/>
        <ContentControl x:Name='StatusBadge' Style='{DynamicResource Pill}'/>
      </StackPanel>
    </DockPanel>
    <ContentControl x:Name='PhoneHost' DockPanel.Dock='Top' Focusable='False' HorizontalAlignment='Center' Margin='0,0,0,14'/>
    <TextBlock x:Name='Facts' DockPanel.Dock='Top' Style='{DynamicResource Muted}' TextAlignment='Center' TextTrimming='CharacterEllipsis' TextWrapping='NoWrap' Margin='0,0,0,10'/>
    <UniformGrid x:Name='PhoneNav' DockPanel.Dock='Top' AutomationProperties.Name='Phone'/>
  </DockPanel>
  <Border Grid.Column='1' Background='{DynamicResource Background}' CornerRadius='16,0,0,0'>
    <DockPanel>
      <DockPanel x:Name='Header' DockPanel.Dock='Top' Margin='18,12,20,0' MinHeight='40'>
        <StackPanel x:Name='Tools' DockPanel.Dock='Right' Orientation='Horizontal' VerticalAlignment='Center' Margin='8,0,0,0'>
          <Button x:Name='NoticeButton' Style='{DynamicResource Button}' duet:Design.Glyph='{DynamicResource Icon.Download}' VerticalAlignment='Center' Margin='0,0,8,0'/>
          <Button x:Name='SearchButton' Style='{DynamicResource Button}' Foreground='{DynamicResource TextMuted}' Padding='10,5,14,5' Margin='0,0,8,0' duet:Design.Glyph='{DynamicResource Icon.Search}' AutomationProperties.Name='Search'/>
          <RadioButton x:Name='SettingsNav' GroupName='Nav' Style='{DynamicResource RailItem}' duet:Design.Glyph='{DynamicResource Icon.Settings}' Content='Settings' AutomationProperties.Name='Settings'/>
        </StackPanel>
        <Grid x:Name='TabArea' VerticalAlignment='Center'>
          <StackPanel x:Name='Nav' Orientation='Horizontal' HorizontalAlignment='Left' AutomationProperties.Name='Pages'/>
          <Border x:Name='TabMark' Width='1' Height='2' CornerRadius='1' Background='{DynamicResource Accent}' HorizontalAlignment='Left' VerticalAlignment='Bottom' Margin='0,0,0,-5' IsHitTestVisible='False' Visibility='Hidden'><Border.RenderTransform><TranslateTransform/></Border.RenderTransform></Border>
        </Grid>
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
        readonly Page overview;
        readonly Page pair;
        readonly Page settings;
        readonly Dictionary<object, RadioButton> navigation = new Dictionary<object, RadioButton>();
        readonly Dictionary<Page, RailPage> railPages = new Dictionary<Page, RailPage>();
        readonly Dictionary<RailPage, Page> builtPages = new Dictionary<RailPage, Page>();
        readonly Dictionary<Feature, RailPage> featurePages = new Dictionary<Feature, RailPage>();
        readonly CommandPalette palette;
        readonly Dictionary<RailPage, PhoneTile> tiles = new Dictionary<RailPage, PhoneTile>();
        readonly LinkMark mark = new LinkMark();
        readonly PhoneFace face;
        string notice;
        TabLook tabLook;
        double headerRoom;
        double fitted;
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
            Find<ContentControl>("PhoneHost").Content = face = new PhoneFace(link, features);
            AllowDrop = true;
            Drop += (s, e) =>
            {
                if (e.Data.GetData(DataFormats.FileDrop) is string[] files) features.Included.Any(feature => feature.TakeFiles(files));
            };

            foreach (var rail in features.Tabs.Concat(features.PhonePages))
                foreach (var feature in rail.Features) featurePages[feature] = rail;
            overview = new OverviewPage(link, features.All, featurePages.ContainsKey, feature => Open(featurePages[feature]));
            pair = new PairPage(link);
            settings = new SettingsPage(link, () => Open(pair), Hosted(feature => feature.CreateSettingsSection()), Hosted(feature => feature.CreateExtension()), features.All.Select(feature => feature.CreateAboutSection()).OfType<Page>().ToArray());
            var nav = Find<StackPanel>("Nav");
            nav.Children.Add(Navigate(overview, "Home", "Home", "Tab"));
            foreach (var rail in features.Tabs) nav.Children.Add(Navigate(rail, rail.Title, rail.Glyph, "Tab"));
            foreach (var rail in features.PhonePages)
            {
                tiles[rail] = new PhoneTile(rail, Navigate(rail, rail.Title, rail.Glyph, "TileMore"));
                Find<UniformGrid>("PhoneNav").Children.Add(tiles[rail]);
            }
            nav.Children.Add(Navigate(pair, "Pair a phone", "Plus", "Tab"));
            navigation[settings] = Find<RadioButton>("SettingsNav");
            navigation[settings].Checked += (s, e) => Open(settings);

            root.SizeChanged += (s, e) => Fit(e.NewSize.Width, e.NewSize.Height);
            Find<StackPanel>("Nav").SizeChanged += (s, e) =>
            {
                PlaceMark(IsLoaded);
                FitHeader();
            };
            Loaded += (s, e) =>
            {
                Design.Rise(face);
                Design.Cascade(tiles.Values);
                current.Arrive();
            };
            Fit(Width / Design.Zoom.ScaleX, Height / Design.Zoom.ScaleY);
            Find<RadioButton>("SettingsNav").ToolTip = Design.Tip("Settings", "Ctrl+,");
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
            Find<Button>("SearchButton").Click += (s, e) => palette.Open();
            Find<Button>("NoticeButton").Click += (s, e) =>
            {
                Open(settings);
                ((SettingsPage)settings).ShowAbout();
            };
            Find<Button>("ResultDismiss").Click += (s, e) =>
            {
                foreach (var feature in Shown()) feature.ClearResult();
            };
            Find<Button>("LinkButton").Click += (s, e) =>
            {
                if (link.State == LinkState.Disconnected) link.Reconnect();
                else link.Disconnect();
            };
            link.Changed += Render;
            foreach (var feature in features.All) feature.Changed += Render;
            face.Attach();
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
                face.Detach();
            };
            Open(link.Phone == null ? pair : overview);
            Render();
        }

        T Find<T>(string name) where T : class => root.FindName(name) as T;

        Tuple<Feature, Page>[] Hosted(Func<Feature, FrameworkElement> create) =>
            features.All.Select(feature => Tuple.Create(feature, create(feature) as Page)).Where(hosted => hosted.Item2 != null).ToArray();

        bool Offered(RailPage rail) => rail.Features.Any(feature => feature.Included);

        void StepInterfaceSize(int step)
        {
            var sizes = Design.InterfaceSizes;
            link.Settings.UseInterfaceSize(step == 0 ? 100 : sizes[Math.Max(0, Math.Min(sizes.Length - 1, Array.IndexOf(sizes, Design.InterfaceSize) + step))]);
        }

        internal void Fit(double width, double height)
        {
            fitted = face.Ratio;
            var folded = width < 900;
            var compact = width < 760;
            var room = Math.Max(0, height - AroundPhone);
            var rail = folded ? Folded : Math.Max(Narrowest, Math.Min(Math.Max(Widest, width * 0.2), room / fitted));
            var column = Find<DockPanel>("Rail");
            column.MinWidth = folded ? Folded : Narrowest;
            column.Width = rail;
            column.Margin = new Thickness(folded ? 6 : 16, 18, folded ? 6 : 16, 16);
            if (!folded) face.Fit(rail, room);
            var shown = folded ? Visibility.Collapsed : Visibility.Visible;
            foreach (var part in new[] { "PhoneHost", "Names" }) Find<UIElement>(part).Visibility = shown;
            var strip = Find<UniformGrid>("PhoneNav");
            strip.Rows = folded ? 0 : 1;
            strip.Columns = folded ? 1 : 0;
            Find<DockPanel>("Who").LastChildFill = !folded;
            Find<ContentControl>("MarkHost").Margin = new Thickness(folded ? 11 : 0, 0, 0, 0);
            foreach (var tile in tiles.Values) tile.Fold(folded);
            Find<Button>("SearchButton").Content = width < 1000 ? null : "Search";
            Find<Button>("SearchButton").Padding = new Thickness(10, 5, width < 1000 ? 2 : 14, 5);
            Find<ScrollViewer>("Scroller").Padding = new Thickness(compact ? 16 : 28, 18, compact ? 12 : 20, compact ? 16 : 20);
            Find<Border>("ResultBand").Margin = new Thickness(compact ? 16 : 28, 12, compact ? 16 : 28, 0);
            var header = Find<DockPanel>("Header").Margin;
            headerRoom = width - rail - column.Margin.Left - column.Margin.Right - header.Left - header.Right;
            if (current != null) FitHeader();
            ShowLink();
        }

        void ShowLink()
        {
            var phone = link.Phone;
            var folded = Find<UIElement>("PhoneHost").Visibility != Visibility.Visible;
            Design.Reveal(Find<Button>("LinkButton"), !folded && phone != null && link.State != LinkState.Pairing && current != pair);
            Find<TextBlock>("Facts").Visibility = folded || phone == null ? Visibility.Collapsed : Visibility.Visible;
        }

        List<RadioButton> Destinations() => Find<StackPanel>("Nav").Children.OfType<RadioButton>().Concat(features.PhonePages.Select(rail => navigation[rail])).Where(item => item.Visibility == Visibility.Visible).ToList();

        static bool Matches(string text, string query) => text.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;

        PaletteEntry ViewEntry(RadioButton item, string shortcut) => new PaletteEntry((string)item.Content, shortcut, Design.GetGlyph(item), () => item.IsChecked = true);

        IEnumerable<Tuple<string, PaletteEntry>> Palette(string query)
        {
            var views = Destinations().Select((item, index) => ViewEntry(item, index < 9 ? "Ctrl+" + (index + 1) : "")).Concat(new[] { ViewEntry(navigation[settings], "Ctrl+,"), new PaletteEntry("About", "", Design.GetGlyph(navigation[settings]), () =>
            {
                navigation[settings].IsChecked = true;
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
            if (e.Key == Key.OemComma) navigation[settings].IsChecked = true;
            else if (index >= 0 && index < items.Count) items[index].IsChecked = true;
            else return;
            e.Handled = true;
        }

        RadioButton Navigate(object destination, string label, string glyph, string look)
        {
            var item = new RadioButton { Content = label, GroupName = "Nav", Style = (Style)root.FindResource(look), ToolTip = label };
            Design.SetGlyph(item, (Geometry)Design.Shared["Icon." + glyph]);
            AutomationProperties.SetName(item, label);
            item.Checked += (s, e) => Open(destination);
            navigation[destination] = item;
            return item;
        }

        void ShowHome() => Open(overview);

        public void OfferInvite(string link)
        {
            Open(settings);
            ((SettingsPage)settings).OfferInvite(link);
        }

        void Open(object destination)
        {
            navigation[destination].IsChecked = true;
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
            Find<ContentControl>("PageHost").Content = page;
            Find<ScrollViewer>("Scroller").ScrollToTop();
            page.Attach();
            Render();
            if (IsLoaded) page.Arrive();
            PlaceMark(IsLoaded);
        }

        void FitHeader()
        {
            var tools = Find<StackPanel>("Tools");
            var noticeButton = Find<Button>("NoticeButton");
            var parts = Find<StackPanel>("Nav").Children.Cast<UIElement>().Concat(tools.Children.OfType<ButtonBase>()).ToList();
            double Spare()
            {
                Remeasure(noticeButton);
                foreach (var part in parts) part.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                return headerRoom - 24 - parts.Sum(part => part.DesiredSize.Width);
            }
            noticeButton.Content = null;
            foreach (var look in new[] { TabLook.Words, TabLook.Icons, TabLook.Tight })
            {
                Dress(look);
                if (Spare() >= 0) break;
            }
            noticeButton.Content = notice;
            if (Spare() < 0) noticeButton.Content = null;
            noticeButton.ToolTip = noticeButton.Content == null ? notice : null;
            current.PlaceStrip(Spare() >= current.StripWidth ? tools : null);
        }

        void Dress(TabLook look)
        {
            if (tabLook == look) return;
            tabLook = look;
            var side = look == TabLook.Words ? 10 : look == TabLook.Icons ? 8 : 5;
            var resources = Find<StackPanel>("Nav").Resources;
            resources["TabLabels"] = look == TabLook.Words ? Visibility.Visible : Visibility.Collapsed;
            resources["TabGlyphs"] = look == TabLook.Words ? Visibility.Collapsed : Visibility.Visible;
            resources["TabChosenLabel"] = look == TabLook.Tight ? Visibility.Collapsed : Visibility.Visible;
            resources["TabLabelMargin"] = new Thickness(look == TabLook.Words ? 0 : 4, 0, 0, 0);
            resources["TabPadding"] = new Thickness(side, 6, side, 6);
            resources["TabCountMargin"] = new Thickness(look == TabLook.Words ? 6 : 2, 1, 0, 0);
            Remeasure(Find<StackPanel>("Nav"));
        }

        static void Remeasure(DependencyObject part)
        {
            (part as UIElement)?.InvalidateMeasure();
            for (var child = 0; child < VisualTreeHelper.GetChildrenCount(part); child++) Remeasure(VisualTreeHelper.GetChild(part, child));
        }

        void PlaceMark(bool animate)
        {
            var bar = Find<Border>("TabMark");
            var chosen = Find<StackPanel>("Nav").Children.OfType<RadioButton>().FirstOrDefault(item => item.IsChecked == true && item.Visibility == Visibility.Visible && item.ActualWidth > 0);
            if (chosen == null)
            {
                bar.Visibility = Visibility.Hidden;
                return;
            }
            var settled = bar.Visibility == Visibility.Visible;
            bar.Visibility = Visibility.Visible;
            var padding = (Thickness)chosen.FindResource("TabPadding");
            Design.Glide((TranslateTransform)bar.RenderTransform, TranslateTransform.XProperty, chosen.TranslatePoint(new Point(), Find<Grid>("TabArea")).X + padding.Left, animate && settled);
            Design.Glide(bar, WidthProperty, Math.Max(1, chosen.ActualWidth - padding.Left - padding.Right), animate && settled);
        }

        Page Built(RailPage rail)
        {
            if (!builtPages.TryGetValue(rail, out var page))
            {
                page = rail.Create();
                if (rail.Lead == null) page.Untitle();
                builtPages[rail] = page;
                railPages[page] = rail;
            }
            return page;
        }

        IEnumerable<Feature> Shown() => railPages.TryGetValue(current ?? overview, out var rail) ? rail.Features.Where(feature => feature.Included) : Enumerable.Empty<Feature>();

        void Render()
        {
            var phone = link.Phone;
            if (phone == null && current != pair && current != settings)
            {
                Open(pair);
                return;
            }
            if (fitted != face.Ratio) Fit(root.ActualWidth, root.ActualHeight);
            if (railPages.TryGetValue(current ?? overview, out var open) && !Offered(open))
            {
                Open(overview);
                return;
            }
            foreach (var tile in tiles) tile.Value.Render(phone != null && Offered(tile.Key));
            foreach (var entry in navigation.Where(entry => entry.Key != settings && !(entry.Key is RailPage rail && tiles.ContainsKey(rail))))
                entry.Value.Visibility = entry.Key == pair ? (phone == null || current == pair ? Visibility.Visible : Visibility.Collapsed)
                    : phone == null || (entry.Key is RailPage rail && !Offered(rail)) ? Visibility.Collapsed : Visibility.Visible;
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
            facts.Text = phone == null ? "" : string.Join(" · ", new[] { phone.Model == phone.Name ? null : phone.Model, link.AndroidVersion == null ? null : "Android " + link.AndroidVersion }
                .Concat(features.Included.Where(feature => feature.Title == null).Select(feature => feature.Status))
                .Where(part => !string.IsNullOrEmpty(part)));
            facts.ToolTip = facts.Text.Length == 0 ? null : facts.Text;
            var items = Destinations();
            for (var index = 0; index < items.Count; index++) items[index].ToolTip = Design.Tip((string)items[index].Content, index < 9 ? "Ctrl+" + (index + 1) : null);
            foreach (var rail in navigation.Keys.OfType<RailPage>())
            {
                var attention = rail.Features.Where(feature => feature.Included).Sum(feature => feature.Attention);
                Design.SetBadge(navigation[rail], attention == 0 ? null : attention > 99 ? "99+" : attention.ToString());
            }
            var shown = Shown().FirstOrDefault(feature => feature.ResultLine != null);
            Design.Reveal(Find<Border>("ResultBand"), shown?.ResultLine != null);
            Find<TextBlock>("ResultText").Text = shown?.ResultLine;
            Find<TextBlock>("ResultText").SetResourceReference(TextBlock.ForegroundProperty, shown?.ResultFailed == true ? "Danger" : "Text");
            notice = features.Included.Select(feature => feature.Notice).FirstOrDefault(text => text != null);
            Design.Reveal(Find<Button>("NoticeButton"), notice != null);
            FitHeader();
            var button = Find<Button>("LinkButton");
            var label = state == LinkState.Disconnected ? "Connect" : state == LinkState.Connected ? "Disconnect" : "Cancel";
            button.ToolTip = label;
            AutomationProperties.SetName(button, label);
            Design.SetGlyph(button, (Geometry)Design.Shared["Icon." + (state == LinkState.Disconnected ? "Link" : state == LinkState.Connected ? "Power" : "Close")]);
            ShowLink();
        }
    }
}
