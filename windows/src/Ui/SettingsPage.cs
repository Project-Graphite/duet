using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace Duet
{
    partial class Settings
    {
        public string Theme = "dark";
        public int InterfaceSize = 100;

        public void UseInterfaceSize(int percent)
        {
            InterfaceSize = percent;
            Save();
            Design.UseInterfaceSize(percent);
        }
    }

    sealed class SettingsPage : Page
    {
        static readonly string[] Themes = { "system", "light", "dark" };
        static readonly string[] Places = { "top-start", "top", "top-end", "bottom-start", "bottom", "bottom-end" };
        static readonly int[] Seconds = { 2, 4, 8, 15 };

        static readonly string Layout = ViewFrame.Xaml("Settings", @"
  <TextBlock Style='{DynamicResource Section}' Text='This PC'/>"
            + ViewFrame.Sheet(ViewFrame.SwitchRow("StartupSwitch", "Start Duet when I sign in")
            + ViewFrame.SettingRow("Appearance", ViewFrame.Segments("ThemeOptions"))
            + ViewFrame.LabelledRow(@"<StackPanel VerticalAlignment='Center'><TextBlock Style='{DynamicResource SettingLabel}' Text='Pop-ups'/><TextBlock x:Name='PopupsNote' Style='{DynamicResource Muted}'/></StackPanel>", ViewFrame.Segments("PopupLevels"), true)) + @"
  <TextBlock Style='{DynamicResource Section}' Text='Your phone'/>"
            + ViewFrame.Sheet(@"
      <Border Style='{DynamicResource SettingRow}'>
        <Grid>
          <Grid.ColumnDefinitions><ColumnDefinition/><ColumnDefinition Width='Auto' SharedSizeGroup='Control'/></Grid.ColumnDefinitions>
          <TextBlock x:Name='PairedText' Style='{DynamicResource SettingLabel}' TextTrimming='CharacterEllipsis' TextWrapping='NoWrap'/>
          <Button x:Name='PairOtherButton' Grid.Column='1' Style='{DynamicResource Button}' HorizontalAlignment='Right' Margin='12,0,0,0'/>
        </Grid>
      </Border>
      <StackPanel x:Name='ExtensionsHost'/>
      <Border x:Name='ForgetRow' Style='{DynamicResource SettingRow}' BorderThickness='0'>
        <Grid>
          <Grid.ColumnDefinitions><ColumnDefinition/><ColumnDefinition Width='Auto' SharedSizeGroup='Control'/></Grid.ColumnDefinitions>
          <TextBlock Style='{DynamicResource SettingLabel}' Text='Forget this phone'/>
          <Button x:Name='ForgetButton' Grid.Column='1' Style='{DynamicResource DangerButton}' HorizontalAlignment='Right' Margin='12,0,0,0' Content='Forget'/>
        </Grid>
      </Border>
      <StackPanel x:Name='ForgetConfirm' Margin='0,12,0,16' Visibility='Collapsed'>
        <TextBlock x:Name='ForgetQuestion' Style='{DynamicResource Body}'/>
        <WrapPanel Margin='0,12,0,0'>
          <Button x:Name='ForgetYesButton' Style='{DynamicResource DangerButton}' Margin='0,0,8,0' Content='Forget'/>
          <Button x:Name='ForgetNoButton' Style='{DynamicResource Button}' Content='Cancel'/>
        </WrapPanel>
      </StackPanel>") + @"
  <TextBlock Style='{DynamicResource Section}' Text='Use Duet anywhere'/>"
            + ViewFrame.Sheet(ViewFrame.SwitchRow("AwaySwitch", "Away mode", AwayDetail, true) + @"
      <ContentControl x:Name='RelaySectionHost' Focusable='False'/>
      <Border x:Name='DirectRow' BorderBrush='{DynamicResource Outline}' BorderThickness='0,1,0,0'>"
            + ViewFrame.SwitchRow("DirectSwitch", "Connect directly too", "Faster when it works. Opens one port on your router.", true) + @"
      </Border>
      <StackPanel x:Name='AwayDetails'>
      <TextBlock x:Name='AwayReachability' Style='{DynamicResource Muted}' Margin='0,0,0,8'/>
      <TextBlock Style='{DynamicResource Muted}' Margin='0,0,0,8' Text='If your home address changes while you are away, your phone cannot learn the new address until it connects at home again. If Duet is closed unexpectedly, the port can stay open on your router until Duet next runs.'/>
      <Border Style='{DynamicResource SettingRow}' BorderThickness='0'>
        <Expander x:Name='AwayDisclosure' Style='{DynamicResource Disclosure}' Header='Custom address'>
          <StackPanel>
            <DockPanel>
              <Button x:Name='SaveAwayAddress' DockPanel.Dock='Right' Style='{DynamicResource Button}' Content='Save' Margin='8,0,0,0'/>
              <TextBox x:Name='AwayAddress' Style='{DynamicResource Field}' AutomationProperties.Name='Custom address'/>
            </DockPanel>
            <TextBlock x:Name='AwayNote' Style='{DynamicResource Muted}' Margin='0,8,0,0'/>
          </StackPanel>
        </Expander>
      </Border>
      </StackPanel>") + @"
  <Border Style='{DynamicResource Panel}' Padding='20,14' Margin='0,0,0,16'>
    <Expander x:Name='MoreOptions' Style='{DynamicResource Disclosure}' Header='More options'>
      <StackPanel Grid.IsSharedSizeScope='True'>"
            + ViewFrame.SettingRow("Interface size", ViewFrame.Segments("InterfaceOptions"))
            + ViewFrame.SettingRow("Connect over", ViewFrame.Segments("ConnectOptions")) + @"
        <TextBlock x:Name='ConnectNote' Style='{DynamicResource Muted}' Margin='0,0,0,12'/>"
            + ViewFrame.SwitchRow("LockSwitch", "Stop when the PC locks or sleeps")
            + ViewFrame.LabelledRow(@"<StackPanel VerticalAlignment='Center'><TextBlock Style='{DynamicResource SettingLabel}' Text='Received files'/><TextBlock x:Name='ReceiveText' Style='{DynamicResource Muted}' TextWrapping='Wrap'/></StackPanel>", "<Button x:Name='FolderButton' Grid.Column='1' Style='{DynamicResource Button}' HorizontalAlignment='Right' Margin='12,0,0,0' Content='Open folder'/>") + @"
        <StackPanel x:Name='SectionsHost'/>"
            + ViewFrame.LabelledRow(@"<StackPanel VerticalAlignment='Center'><TextBlock Style='{DynamicResource SettingLabel}' Text='Pop-ups show at'/><TextBlock Style='{DynamicResource Muted}' TextWrapping='Wrap' Text='Or drag one anywhere. Lattice, Beacon and Slate use the same place.'/></StackPanel>", ViewFrame.Segments("PopupPlaces", 2))
            + ViewFrame.LabelledRow(@"<StackPanel VerticalAlignment='Center'><TextBlock Style='{DynamicResource SettingLabel}' Text='They stay at least'/><TextBlock Style='{DynamicResource Muted}' TextWrapping='Wrap' Text='Longer when there is more to read.'/></StackPanel>", ViewFrame.Segments("PopupSeconds"))
            + ViewFrame.SwitchRow("PopupGames", "Pop-ups over full-screen games and videos") + @"
        <Border Style='{DynamicResource SettingRow}'>
          <Expander x:Name='PopupsDisclosure' Style='{DynamicResource Disclosure}' Header='Choose each pop-up'><StackPanel x:Name='PopupSwitches'/></Expander>
        </Border>"
            + ViewFrame.SwitchRow("OnlySwitch", "Only selected features", OnlyDetail, true, "<StackPanel x:Name='FeatureSwitches' Margin='0,8,0,0'/>") + @"
      </StackPanel>
    </Expander>
  </Border>
  <TextBlock x:Name='AboutHeading' Style='{DynamicResource Section}' Text='About and updates'/>
  <ContentControl x:Name='AboutHost' Focusable='False'/>");
        const string OnlyDetail = "Everything else is switched off and removed from Duet on this PC and on your phone.";
        const string AwayDetail = "Stay connected when the phone and PC are on different networks.";
        string shownAway;
        readonly RelaySection relay;
        readonly Page[] hosted;
        readonly Tuple<Feature, Page>[] sections;
        readonly Tuple<Feature, Page>[] extensions;
        readonly List<Tuple<FeatureChoice, ToggleButton>> featureSwitches = new List<Tuple<FeatureChoice, ToggleButton>>();
        readonly List<Tuple<PopupKind, ToggleButton>> popupSwitches = new List<Tuple<PopupKind, ToggleButton>>();

        public SettingsPage(PhoneLink link, Action pairAnother, Tuple<Feature, Page>[] sections, Tuple<Feature, Page>[] extensions, Page[] updates) : base(link, new Feature[0], Layout)
        {
            this.sections = sections;
            this.extensions = extensions;
            var about = new AboutSection(link, updates);
            Find<ContentControl>("AboutHost").Content = about;
            relay = new RelaySection(link);
            Find<ContentControl>("RelaySectionHost").Content = relay;
            hosted = sections.Concat(extensions).Select(part => part.Item2).Concat(new Page[] { relay, about }).ToArray();
            foreach (var section in sections) Find<StackPanel>("SectionsHost").Children.Add(section.Item2);
            var settings = link.Settings;
            Options("ConnectOptions", "Connect over", new[] { Tuple.Create("Auto", (int)ConnectOver.Auto), Tuple.Create("Wi-Fi", (int)ConnectOver.WiFi), Tuple.Create("Bluetooth", (int)ConnectOver.Bluetooth) }, (int)settings.ConnectOver, value =>
            {
                settings.ConnectOver = (ConnectOver)value;
                settings.Save();
                link.ApplyConnectOver();
            });
            Options("ThemeOptions", "Appearance", new[] { Tuple.Create("System", 0), Tuple.Create("Light", 1), Tuple.Create("Dark", 2) }, Math.Max(0, Array.IndexOf(Themes, settings.Theme)), value =>
            {
                settings.Theme = Themes[value];
                settings.Save();
                Design.Use(settings.Theme);
            });
            Options("InterfaceOptions", "Interface size", Design.InterfaceSizes.Select(size => Tuple.Create(size + "%", size)).ToArray(), settings.InterfaceSize, value =>
            {
                if (value != settings.InterfaceSize) settings.UseInterfaceSize(value);
            });
            Toggle("LockSwitch", link.StopOnLock);
            var address = Find<TextBox>("AwayAddress");
            address.Text = shownAway = settings.AwayAddress ?? "";
            address.TextChanged += (s, e) => RenderAwaySettings();
            On("SaveAwayAddress", () =>
            {
                link.AwayAddress.Set(address.Text.Trim());
                address.Text = shownAway = settings.AwayAddress;
            });
            Toggle("AwaySwitch", link.Away);
            Toggle("DirectSwitch", settings.AwayDirect, link.ConnectDirectly);
            Toggle("StartupSwitch", StartupShortcut.Exists, on =>
            {
                if (on) StartupShortcut.Create();
                else StartupShortcut.Remove();
            });
            foreach (var kind in Popups.Kinds)
            {
                var toggle = new ToggleButton { Style = Look("Switch"), Content = kind.Item2, Tag = kind.Item3 };
                toggle.Click += (s, e) =>
                {
                    Popups.Set(settings, kind.Item1, toggle.IsChecked == true);
                };
                Find<StackPanel>("PopupSwitches").Children.Add(toggle);
                popupSwitches.Add(Tuple.Create(kind.Item1, toggle));
            }
            Find<ToggleButton>("OnlySwitch").Click += (s, e) => link.LimitFeatures(((ToggleButton)s).IsChecked == true);
            foreach (var choice in link.Choices)
            {
                var toggle = new ToggleButton { Style = Look("Switch"), Content = choice.Title };
                toggle.Click += (s, e) => link.SelectFeature(choice.Id, toggle.IsChecked == true);
                Find<StackPanel>("FeatureSwitches").Children.Add(toggle);
                featureSwitches.Add(Tuple.Create(choice, toggle));
            }
            Options("PopupLevels", "Pop-ups", new[] { Tuple.Create("Off", (int)PopupLevel.Off), Tuple.Create("Important", (int)PopupLevel.Important), Tuple.Create("All", (int)PopupLevel.All) }, (int)Popups.Level(settings), value =>
            {
                if (value != (int)Popups.Level(settings)) Popups.Use(settings, (PopupLevel)value);
            });
            var cards = Toasts.Settings();
            Options("PopupPlaces", "Pop-ups show at", new[] { "Top left", "Top", "Top right", "Bottom left", "Bottom", "Bottom right" }.Select(Tuple.Create<string, int>).ToArray(), Array.IndexOf(Places, cards.Str("place")), value =>
            {
                if (Places[value] != Toasts.Settings().Str("place")) Toasts.Change("place", Places[value]);
            });
            Options("PopupSeconds", "Pop-ups stay at least", Seconds.Select(seconds => Tuple.Create(seconds + " s", seconds)).ToArray(), cards.Int("seconds") ?? 0, value =>
            {
                if (value != Toasts.Settings().Int("seconds")) Toasts.Change("seconds", value);
            });
            Toggle("PopupGames", cards.Bool("games"), on => Toasts.Change("games", on));
            On("PairOtherButton", pairAnother);
            On("FolderButton", () =>
            {
                Directory.CreateDirectory(FileTransfer.ReceiveFolder);
                Process.Start("explorer.exe", "\"" + FileTransfer.ReceiveFolder + "\"");
            });
            Text("ReceiveText", FileTransfer.ReceiveFolder);
            On("ForgetButton", () => Confirming(true));
            On("ForgetNoButton", () => Confirming(false));
            On("ForgetYesButton", () =>
            {
                Confirming(false);
                link.Forget();
            });
            var host = Find<StackPanel>("ExtensionsHost");
            foreach (var extension in extensions) host.Children.Add(extension.Item2);
        }

        public void ShowAbout() => Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, new Action(() => Find<FrameworkElement>("AboutHeading").BringIntoView()));

        public void OfferInvite(string link) => relay.Offer(link);

        void Confirming(bool asking)
        {
            Text("ForgetQuestion", "Forget " + Link.Phone?.Name + "? You can pair it again later.");
            Show("ForgetConfirm", asking);
            Show("ForgetRow", !asking && Link.Phone != null);
            if (asking) Find<Button>("ForgetNoButton").Focus();
        }

        public override FrameworkElement Resolve(string name) => base.Resolve(name) ?? hosted.Select(page => page.Resolve(name)).FirstOrDefault(found => found != null);

        protected override void Shown()
        {
            Design.InterfaceSizeChanged += Refresh;
            Popups.Changed += Refresh;
            foreach (var page in hosted) page.Attach();
        }

        protected override void Hidden()
        {
            Design.InterfaceSizeChanged -= Refresh;
            Popups.Changed -= Refresh;
            Confirming(false);
            foreach (var page in hosted) page.Detach();
        }

        public override void Render()
        {
            var phone = Link.Phone;
            var settings = Link.Settings;
            var radio = Link.BluetoothRadio;
            var interfaceOptions = Find<Panel>("InterfaceOptions").Children;
            for (var index = 0; index < interfaceOptions.Count; index++) ((RadioButton)interfaceOptions[index]).IsChecked = Design.InterfaceSizes[index] == settings.InterfaceSize;
            Find<ToggleButton>("OnlySwitch").IsChecked = Link.OnlySelected;
            Show("FeatureSwitches", Link.OnlySelected);
            foreach (var item in featureSwitches)
            {
                item.Item2.IsChecked = settings.FeaturesSelected.Contains(item.Item1.Id);
                item.Item2.Visibility = item.Item1.Features.Any(feature => feature.Offered) ? Visibility.Visible : Visibility.Collapsed;
            }
            foreach (var part in sections.Concat(extensions).Where(part => Link.Chooses(part.Item1))) part.Item2.Visibility = part.Item1.Included ? Visibility.Visible : Visibility.Collapsed;
            Show("ExtensionsHost", extensions.Any(extension => extension.Item1.Included));
            foreach (var item in popupSwitches)
            {
                item.Item2.IsChecked = Popups.Allows(settings, item.Item1);
                item.Item2.Visibility = Link.Shows(item.Item1) ? Visibility.Visible : Visibility.Collapsed;
            }
            var level = Popups.Level(settings);
            var levels = Find<Panel>("PopupLevels").Children;
            for (var index = 0; index < levels.Count; index++) ((RadioButton)levels[index]).IsChecked = (int)level == index;
            Text("PopupsNote", level == PopupLevel.Off ? "Everything waits in the app and the tray." : level == PopupLevel.Important ? "Calls, messages and your phone ringing this PC." : level == PopupLevel.All ? "Everything that happens on your phone." : "Your own choice, under More options.");
            var cards = Toasts.Settings();
            var places = Find<Panel>("PopupPlaces").Children;
            for (var index = 0; index < places.Count; index++) ((RadioButton)places[index]).IsChecked = Places[index] == cards.Str("place");
            var seconds = Find<Panel>("PopupSeconds").Children;
            for (var index = 0; index < seconds.Count; index++) ((RadioButton)seconds[index]).IsChecked = Seconds[index] == cards.Int("seconds");
            Find<ToggleButton>("PopupGames").IsChecked = cards.Bool("games");
            Text("PairedText", phone == null ? "No phone paired" : phone.Name + (string.IsNullOrEmpty(phone.Model) || phone.Model == phone.Name ? "" : " · " + phone.Model));
            Show("ForgetRow", phone != null && Find<UIElement>("ForgetConfirm").Visibility != Visibility.Visible);
            Find<Button>("PairOtherButton").Content = phone == null ? "Pair a phone" : "Pair a different phone";
            Allow("ConnectOptions", 2, radio != BluetoothRadio.Missing);
            Text("ConnectNote", radio == BluetoothRadio.Missing ? "This PC has no Bluetooth."
                : radio == BluetoothRadio.Off && settings.ConnectOver != ConnectOver.WiFi ? "Bluetooth is off on this PC."
                : "");
            Show("ConnectNote", radio == BluetoothRadio.Missing || (radio == BluetoothRadio.Off && settings.ConnectOver != ConnectOver.WiFi));
            RenderAwaySettings();
        }

        void RenderAwaySettings()
        {
            var saved = Link.Settings.AwayAddress ?? "";
            var field = Find<TextBox>("AwayAddress");
            if (saved != shownAway)
            {
                var edited = field.Text.Trim() != shownAway;
                shownAway = saved;
                if (!edited) field.Text = saved;
            }
            var draft = field.Text.Trim();
            var normalized = AwayEndpoints.Normalize(draft);
            var valid = normalized != null;
            var disclosure = Find<Expander>("AwayDisclosure");
            disclosure.Tag = string.IsNullOrEmpty(saved) ? "Not set" : saved;
            if (!valid) disclosure.IsExpanded = true;
            Text("AwayReachability", Link.AwayReachability);
            Show("AwayReachability", Link.AwayReachability != null);
            Find<Button>("SaveAwayAddress").IsEnabled = valid && normalized != saved;
            Text("AwayNote", "Enter a host name or IP address, with an optional port.");
            Show("AwayNote", !valid);
            Find<ToggleButton>("DirectSwitch").IsChecked = Link.Settings.AwayDirect;
            Show("DirectRow", Link.Settings.Away && Link.Relay.Joined);
            Show("AwayDetails", Link.Settings.Away && (Link.Settings.AwayDirect || !Link.Relay.Joined));
        }
    }
}
