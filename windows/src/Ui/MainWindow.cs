using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Duet
{
    partial class Settings
    {
        public bool RailCollapsed;
        public int[] WindowPlacement;
    }

    sealed class MainWindow : Window
    {
        [StructLayout(LayoutKind.Sequential)]
        internal struct Placement
        {
            public int Length;
            public int Flags;
            public int ShowCommand;
            public int MinX;
            public int MinY;
            public int MaxX;
            public int MaxY;
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        internal const int ShowNormal = 1;
        internal const int ShowMaximized = 3;
        internal const int RestoreToMaximized = 2;

        [DllImport("user32.dll")]
        static extern bool GetWindowPlacement(IntPtr window, ref Placement placement);

        [DllImport("user32.dll")]
        static extern bool SetWindowPlacement(IntPtr window, ref Placement placement);

        const string Layout = @"
<Grid x:Name='Shell' Background='{DynamicResource Backdrop}'>
  <Grid.ColumnDefinitions><ColumnDefinition Width='Auto'/><ColumnDefinition/></Grid.ColumnDefinitions>
  <Grid x:Name='RailArea'>
  <DockPanel x:Name='Rail' Margin='12,16,8,16' MinWidth='60'>
    <StackPanel DockPanel.Dock='Top' Orientation='Horizontal' Margin='4,0,0,18'>
      <ToggleButton x:Name='RailToggle' Style='{DynamicResource IconButton}' duet:Design.Glyph='{DynamicResource Icon.Menu}' ToolTip='Collapse or expand the menu' AutomationProperties.Name='Menu'/>
      <Image x:Name='HeaderMark' Width='22' Height='22' Margin='10,0,8,0' VerticalAlignment='Center'/>
      <TextBlock x:Name='HeaderTitle' Text='Duet' Style='{DynamicResource Headline}' VerticalAlignment='Center'/>
    </StackPanel>
    <RadioButton x:Name='SettingsNav' DockPanel.Dock='Bottom' Margin='0,0,8,2' GroupName='Nav' Style='{DynamicResource RailItem}' duet:Design.Glyph='{DynamicResource Icon.Settings}' Content='Settings' ToolTip='Settings'/>
    <Border DockPanel.Dock='Bottom' Height='1' Margin='4,8,12,8' Background='{DynamicResource Outline}'/>
    <ScrollViewer Style='{DynamicResource Scroller}' Padding='0,0,8,0'><StackPanel x:Name='Nav' AutomationProperties.Name='Pages'/></ScrollViewer>
  </DockPanel>
  <Border x:Name='RailMark' Width='3' Height='18' CornerRadius='2' Background='{DynamicResource Accent}' HorizontalAlignment='Left' VerticalAlignment='Top' Margin='5,0,0,0' IsHitTestVisible='False' Visibility='Hidden'><Border.RenderTransform><TranslateTransform/></Border.RenderTransform></Border>
  </Grid>
  <Border Grid.Column='1' Background='{DynamicResource Background}' CornerRadius='16,0,0,0'>
    <DockPanel>
      <DockPanel x:Name='Header' DockPanel.Dock='Top' Margin='32,14,28,0'>
        <StackPanel DockPanel.Dock='Right' Orientation='Horizontal' VerticalAlignment='Center' Margin='8,0,0,0'>
          <Button x:Name='NoticeButton' Style='{DynamicResource Button}' duet:Design.Glyph='{DynamicResource Icon.Download}' VerticalAlignment='Center' Margin='0,0,8,0'/>
          <Button x:Name='LinkButton' Style='{DynamicResource SubtleButton}' VerticalAlignment='Center' Margin='0,0,4,0'/>
          <Button x:Name='SearchButton' Style='{DynamicResource IconButton}' duet:Design.Glyph='{DynamicResource Icon.Search}' AutomationProperties.Name='Search'/>
        </StackPanel>
        <WrapPanel VerticalAlignment='Center'>
          <TextBlock x:Name='PhoneName' Style='{DynamicResource BodyStrong}' MaxWidth='320' TextTrimming='CharacterEllipsis' TextWrapping='NoWrap' VerticalAlignment='Center' Margin='0,0,12,0'/>
          <ContentControl x:Name='StatusBadge' Style='{DynamicResource Pill}' Margin='0,0,12,0'/>
          <TextBlock x:Name='Facts' Style='{DynamicResource Muted}' VerticalAlignment='Center'/>
        </WrapPanel>
      </DockPanel>
      <Border x:Name='ResultBand' DockPanel.Dock='Top' Margin='32,8,28,0' Padding='14,6,6,6' CornerRadius='8' Background='{DynamicResource SurfaceRaised}' Visibility='Collapsed'>
        <DockPanel>
          <Button x:Name='ResultDismiss' DockPanel.Dock='Right' Style='{DynamicResource SubtleButton}' Content='Dismiss' Margin='8,0,0,0'/>
          <TextBlock x:Name='ResultText' Style='{DynamicResource Body}' TextWrapping='Wrap' VerticalAlignment='Center'/>
        </DockPanel>
      </Border>
      <ScrollViewer x:Name='Scroller' Style='{DynamicResource Scroller}' Padding='32,12,28,28'>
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
        readonly Dictionary<Border, RailPage[]> navGaps = new Dictionary<Border, RailPage[]>();
        string notice;
        bool compact;
        Page current;

        public MainWindow(PhoneLink link, Features features)
        {
            this.link = link;
            this.features = features;
            Title = "Duet";
            Width = Math.Min(1080, SystemParameters.WorkArea.Width);
            Height = Math.Min(720, SystemParameters.WorkArea.Height);
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            if (link.Settings.WindowPlacement != null) WindowStartupLocation = WindowStartupLocation.Manual;
            LimitSize();
            using (var stream = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("app.ico"))
                Icon = BitmapFrame.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            Design.Chrome(this);
            root = Design.Parse(Layout);
            root.LayoutTransform = Design.Zoom;
            Content = root;
            using (var stream = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("app.ico"))
                Find<Image>("HeaderMark").Source = new IconBitmapDecoder(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames.OrderByDescending(f => f.PixelWidth).First();
            AllowDrop = true;
            Drop += (s, e) =>
            {
                if (e.Data.GetData(DataFormats.FileDrop) is string[] files) features.Included.Any(feature => feature.TakeFiles(files));
            };

            foreach (var group in features.Rail)
                foreach (var rail in group)
                    foreach (var feature in rail.Features) featurePages[feature] = rail;
            overview = new OverviewPage(link, features.All, featurePages.ContainsKey, feature => Open(featurePages[feature]));
            pair = new PairPage(link);
            settings = new SettingsPage(link, () => Open(pair), Hosted(feature => feature.CreateSettingsSection()), Hosted(feature => feature.CreateExtension()), features.All.Select(feature => feature.CreateAboutSection()).OfType<Page>().ToArray());
            var nav = Find<StackPanel>("Nav");
            Navigate(overview, "Home", "Home", nav);
            foreach (var group in features.Rail)
            {
                var gap = new Border { Height = 12 };
                navGaps[gap] = group;
                nav.Children.Add(gap);
                foreach (var rail in group) Navigate(rail, rail.Title, rail.Glyph, nav);
            }
            Navigate(pair, "Pair a phone", "Plus", nav);
            navigation[settings] = Find<RadioButton>("SettingsNav");
            navigation[settings].Checked += (s, e) => Open(settings);

            var railToggle = Find<ToggleButton>("RailToggle");
            railToggle.IsChecked = !link.Settings.RailCollapsed;
            railToggle.Click += (s, e) =>
            {
                link.Settings.RailCollapsed = railToggle.IsChecked != true;
                link.Settings.Save();
                ShowRailLabels(root.ActualWidth > 0 ? root.ActualWidth : Width / Design.Zoom.ScaleX);
            };
            root.SizeChanged += (s, e) => ShowRailLabels(e.NewSize.Width);
            Find<Grid>("RailArea").SizeChanged += (s, e) => PlaceMark(false);
            Find<StackPanel>("Nav").SizeChanged += (s, e) => PlaceMark(false);
            Loaded += (s, e) =>
            {
                Design.Cascade(RailItems());
                current.Arrive();
            };
            ShowRailLabels(Width / Design.Zoom.ScaleX);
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
            };
            Open(link.Phone == null ? pair : overview);
            Render();
        }

        T Find<T>(string name) where T : class => root.FindName(name) as T;

        Tuple<Feature, Page>[] Hosted(Func<Feature, FrameworkElement> create) =>
            features.All.Select(feature => Tuple.Create(feature, create(feature) as Page)).Where(hosted => hosted.Item2 != null).ToArray();

        bool Offered(RailPage rail) => rail.Features.Any(feature => feature.Included);

        void LimitSize() => LimitSize(VisualTreeHelper.GetDpi(this));

        void LimitSize(DpiScale dpi)
        {
            var handle = new WindowInteropHelper(this).Handle;
            var width = SystemParameters.WorkArea.Width;
            var height = SystemParameters.WorkArea.Height;
            if (handle != IntPtr.Zero)
            {
                var working = System.Windows.Forms.Screen.FromHandle(handle).WorkingArea;
                width = working.Width / dpi.DpiScaleX;
                height = working.Height / dpi.DpiScaleY;
            }
            MinWidth = Math.Min(560 * Design.Zoom.ScaleX, width);
            MinHeight = Math.Min(480 * Design.Zoom.ScaleX, height);
        }

        void StepInterfaceSize(int step)
        {
            var sizes = Design.InterfaceSizes;
            link.Settings.UseInterfaceSize(step == 0 ? 100 : sizes[Math.Max(0, Math.Min(sizes.Length - 1, Array.IndexOf(sizes, Design.InterfaceSize) + step))]);
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            if (!(link.Settings.WindowPlacement is int[] saved) || saved.Length != 5) return;
            var placement = new Placement { Length = Marshal.SizeOf(typeof(Placement)), ShowCommand = saved[4] == 1 ? ShowMaximized : ShowNormal, MinX = -1, MinY = -1, MaxX = -1, MaxY = -1, Left = saved[0], Top = saved[1], Right = saved[2], Bottom = saved[3] };
            SetWindowPlacement(new WindowInteropHelper(this).Handle, ref placement);
        }

        internal Placement CurrentPlacement()
        {
            var placement = new Placement { Length = Marshal.SizeOf(typeof(Placement)) };
            GetWindowPlacement(new WindowInteropHelper(this).Handle, ref placement);
            return placement;
        }

        internal void SavePlacement(Placement placement)
        {
            link.Settings.WindowPlacement = new[] { placement.Left, placement.Top, placement.Right, placement.Bottom, placement.ShowCommand == ShowMaximized || (placement.Flags & RestoreToMaximized) != 0 ? 1 : 0 };
            link.Settings.Save();
        }

        internal void ShowRailLabels(double width)
        {
            var automatic = width < 900;
            var labels = !link.Settings.RailCollapsed && !automatic;
            compact = width < 760;
            var shown = labels ? Visibility.Visible : Visibility.Collapsed;
            if (!Equals(root.Resources["RailLabels"], shown)) root.Resources["RailLabels"] = shown;
            Find<DockPanel>("Rail").MinWidth = labels ? 204 : 60;
            Find<ToggleButton>("RailToggle").Visibility = automatic ? Visibility.Collapsed : Visibility.Visible;
            Find<Image>("HeaderMark").Visibility = labels || automatic ? Visibility.Visible : Visibility.Collapsed;
            Find<TextBlock>("HeaderTitle").Visibility = shown;
            Find<TextBlock>("Facts").Visibility = automatic ? Visibility.Collapsed : Visibility.Visible;
            Find<DockPanel>("Header").Margin = new Thickness(compact ? 20 : 32, 14, compact ? 16 : 28, 0);
            Find<Border>("ResultBand").Margin = new Thickness(compact ? 20 : 32, 8, compact ? 16 : 28, 0);
            Find<ScrollViewer>("Scroller").Padding = new Thickness(compact ? 20 : 32, 12, compact ? 16 : 28, compact ? 20 : 28);
            ShowNotice();
        }

        void ShowNotice()
        {
            var noticeButton = Find<Button>("NoticeButton");
            noticeButton.Content = compact ? null : notice;
            noticeButton.ToolTip = compact ? notice : null;
            Design.Reveal(noticeButton, notice != null);
        }

        List<RadioButton> RailItems() => Find<StackPanel>("Nav").Children.OfType<RadioButton>().Where(item => item.Visibility == Visibility.Visible).ToList();

        static bool Matches(string text, string query) => text.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;

        PaletteEntry ViewEntry(RadioButton item, string shortcut) => new PaletteEntry((string)item.Content, shortcut, Design.GetGlyph(item), () => item.IsChecked = true);

        IEnumerable<Tuple<string, PaletteEntry>> Palette(string query)
        {
            var views = RailItems().Select((item, index) => ViewEntry(item, index < 9 ? "Ctrl+" + (index + 1) : "")).Concat(new[] { ViewEntry(navigation[settings], "Ctrl+,"), new PaletteEntry("About", "", Design.GetGlyph(navigation[settings]), () =>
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
            var items = RailItems();
            var index = e.Key >= Key.D1 && e.Key <= Key.D9 ? e.Key - Key.D1 : -1;
            if (e.Key == Key.OemComma) navigation[settings].IsChecked = true;
            else if (index >= 0 && index < items.Count) items[index].IsChecked = true;
            else return;
            e.Handled = true;
        }

        void Navigate(object destination, string label, string glyph, Panel nav)
        {
            var item = new RadioButton { Content = label, GroupName = "Nav", Style = (Style)root.FindResource("RailItem"), ToolTip = label };
            Design.SetGlyph(item, (Geometry)Design.Shared["Icon." + glyph]);
            item.Checked += (s, e) => Open(destination);
            navigation[destination] = item;
            nav.Children.Add(item);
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
            current?.Detach();
            current = page;
            Find<ContentControl>("PageHost").Content = page;
            Find<ScrollViewer>("Scroller").ScrollToTop();
            page.Attach();
            Render();
            if (IsLoaded)
            {
                page.Arrive();
                Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, new Action(() => PlaceMark(true)));
            }
        }

        void PlaceMark(bool animate)
        {
            var mark = Find<Border>("RailMark");
            var chosen = navigation.Values.FirstOrDefault(item => item.IsChecked == true && item.IsVisible && item.ActualHeight > 0);
            if (chosen == null)
            {
                mark.Visibility = Visibility.Hidden;
                return;
            }
            var settled = mark.Visibility == Visibility.Visible;
            mark.Visibility = Visibility.Visible;
            Design.Glide((TranslateTransform)mark.RenderTransform, TranslateTransform.YProperty, chosen.TranslatePoint(new Point(), Find<Grid>("RailArea")).Y + (chosen.ActualHeight - mark.Height) / 2, animate && settled);
        }

        Page Built(RailPage rail)
        {
            if (!builtPages.TryGetValue(rail, out var page))
            {
                page = rail.Create();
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
            if (railPages.TryGetValue(current ?? overview, out var open) && !Offered(open))
            {
                Open(overview);
                return;
            }
            foreach (var entry in navigation.Where(entry => entry.Key != settings))
                entry.Value.Visibility = entry.Key == pair ? (phone == null || current == pair ? Visibility.Visible : Visibility.Collapsed)
                    : phone == null || (entry.Key is RailPage rail && !Offered(rail)) ? Visibility.Collapsed : Visibility.Visible;
            foreach (var gap in navGaps) gap.Key.Visibility = phone == null || !gap.Value.Any(Offered) ? Visibility.Collapsed : Visibility.Visible;
            Find<TextBlock>("PhoneName").Text = phone?.Name ?? "Duet";
            Design.Reveal(Find<TextBlock>("PhoneName"), phone != null);
            var badge = Find<ContentControl>("StatusBadge");
            var state = link.State;
            var busy = LinkText.Tone(link) == "Warning";
            Design.Breathe(badge, busy);
            if (!busy && !Equals(badge.Content, LinkText.State(link))) Design.Settle(badge);
            badge.Content = LinkText.State(link);
            badge.SetResourceReference(ForegroundProperty, LinkText.Tone(link));
            Find<TextBlock>("Facts").Text = phone == null ? "" : string.Join(" · ", new[] { phone.Model == phone.Name ? null : phone.Model, link.AndroidVersion == null ? null : "Android " + link.AndroidVersion }
                .Concat(features.Included.Where(feature => feature.Title == null).Select(feature => feature.Status))
                .Where(part => !string.IsNullOrEmpty(part)));
            var items = RailItems();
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
            ShowNotice();
            var button = Find<Button>("LinkButton");
            var offeredOnHome = current == overview && !link.IsConnected && (state == LinkState.Disconnected || link.PhoneReinstalled);
            Design.Reveal(button, !(phone == null || state == LinkState.Pairing || current == pair || offeredOnHome));
            button.Content = state == LinkState.Disconnected ? "Connect" : state == LinkState.Connected ? "Disconnect" : "Cancel";
        }
    }
}
