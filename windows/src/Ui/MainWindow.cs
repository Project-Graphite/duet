using System;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace Duet
{
    enum View { Home, Pair, Settings, Setup }

    sealed class MainWindow : Window
    {
        const string Layout = @"
<Border xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'
        Background='#0C0C0E' TextElement.Foreground='#E8E8EA' TextElement.FontFamily='Segoe UI Variable Display, Segoe UI'>
" + GraphiteXaml.Resources + @"
  <DockPanel>
    <DockPanel DockPanel.Dock='Top' Margin='24,20,24,14'>
      <Button x:Name='HeaderButton' DockPanel.Dock='Right' Style='{StaticResource Quiet}'/>
      <Image x:Name='HeaderMark' Width='36' Height='36' Margin='0,0,12,0' VerticalAlignment='Center'/>
      <StackPanel VerticalAlignment='Center'>
        <TextBlock Text='project graphite' FontFamily='Cascadia Mono, Consolas' FontSize='11' Foreground='#7D7D87'/>
        <TextBlock x:Name='HeaderTitle' FontSize='22' FontWeight='SemiBold'/>
      </StackPanel>
    </DockPanel>
    <ScrollViewer VerticalScrollBarVisibility='Auto' Padding='24,0,24,10'>
      <Grid>
        <StackPanel x:Name='HomeView'>
          <Border Style='{StaticResource Panel}'>
            <StackPanel Margin='0,0,0,14'>
              <DockPanel>
                <TextBlock x:Name='Battery' DockPanel.Dock='Right' Style='{StaticResource Value}' MinWidth='0'/>
                <TextBlock x:Name='PhoneName' FontSize='18' FontWeight='SemiBold' TextTrimming='CharacterEllipsis'/>
              </DockPanel>
              <TextBlock x:Name='PhoneDetails' Style='{StaticResource Hint}' Margin='0,2,0,10'/>
              <DockPanel>
                <Button x:Name='LinkButton' DockPanel.Dock='Right' VerticalAlignment='Center' Margin='8,0,-12,0'/>
                <Border x:Name='StatusBadge' HorizontalAlignment='Left' VerticalAlignment='Center' CornerRadius='11' BorderThickness='1' Padding='8,2,9,3'>
                  <StackPanel Orientation='Horizontal'>
                    <Ellipse x:Name='StatusDot' Width='6' Height='6' Margin='0,1,6,0' VerticalAlignment='Center'/>
                    <TextBlock x:Name='StatusText' FontSize='12' VerticalAlignment='Center'/>
                  </StackPanel>
                </Border>
              </DockPanel>
            </StackPanel>
          </Border>
          <Border x:Name='SetupPanel' Style='{StaticResource Panel}'>
            <StackPanel>
              <TextBlock Style='{StaticResource Heading}' Text='Set up streaming'/>
              <TextBlock Style='{StaticResource Note}' Text='A one-time step so Duet can stream your phone&apos;s audio and screen at full quality. After this, streaming starts with one click.'/>
              <WrapPanel Margin='0,0,0,6'>
                <Button x:Name='SetupButton' Style='{StaticResource Primary}' Margin='0,0,20,8' Content='Set up streaming'/>
                <Button x:Name='BluetoothAudioButton' Style='{StaticResource Quiet}' Margin='-12,0,8,8' Content='Use Bluetooth audio instead'/>
              </WrapPanel>
            </StackPanel>
          </Border>
          <Border Style='{StaticResource Panel}'>
            <StackPanel>
              <TextBlock Style='{StaticResource Heading}' Text='Stream'/>
              <TextBlock x:Name='StreamHint' Style='{StaticResource Note}'/>
              <UniformGrid Columns='2' Margin='0,0,0,14'>
                <Button x:Name='AudioButton' Margin='0,0,6,0'/>
                <Button x:Name='ScreenButton' Margin='6,0,0,0'/>
              </UniformGrid>
            </StackPanel>
          </Border>
          <Border Style='{StaticResource Panel}'>
            <StackPanel>
              <TextBlock Style='{StaticResource Heading}' Text='Camera'/>
              <TextBlock x:Name='CameraStatus' Style='{StaticResource Note}'/>
              <DockPanel Style='{StaticResource Row}'>
                <ToggleButton x:Name='CameraSwitch' DockPanel.Dock='Right' Style='{StaticResource Switch}' Margin='12,0,0,0' AutomationProperties.Name='Use the phone as this PC&apos;s camera'/>
                <TextBlock Style='{StaticResource Label}' TextWrapping='Wrap' Text='Use the phone as this PC&apos;s camera'/>
              </DockPanel>
              <DockPanel Style='{StaticResource Row}'>
                <Border DockPanel.Dock='Right' Style='{StaticResource Segments}'><StackPanel x:Name='FacingOptions' Orientation='Horizontal'/></Border>
                <TextBlock Style='{StaticResource Label}' Text='Phone camera'/>
              </DockPanel>
            </StackPanel>
          </Border>
          <Border x:Name='ActionsPanel' Style='{StaticResource Panel}'>            <StackPanel>
              <TextBlock Style='{StaticResource Heading}' Text='Phone'/>
              <TextBlock Style='{StaticResource Note}' Text='Drop files on this window to send them to your phone.'/>
              <WrapPanel Margin='0,0,0,6'>
                <Button x:Name='RingButton' Style='{StaticResource Secondary}' Margin='0,0,8,8'/>
                <Button x:Name='ClipboardButton' Style='{StaticResource Secondary}' Margin='0,0,8,8' Content='Send clipboard'/>
                <Button x:Name='FilesButton' Style='{StaticResource Secondary}' Margin='0,0,8,8' Content='Send files'/>
              </WrapPanel>
            </StackPanel>
          </Border>
          <Border Style='{StaticResource Panel}'>
            <StackPanel>
              <DockPanel Style='{StaticResource Lead}'>
                <Button x:Name='ClearButton' DockPanel.Dock='Right' Style='{StaticResource Quiet}' Content='Clear'/>
                <TextBlock Style='{StaticResource Heading}' Text='Notifications' VerticalAlignment='Center' Margin='0'/>
              </DockPanel>
              <TextBlock x:Name='NoNotifications' Style='{StaticResource Note}'/>
              <StackPanel x:Name='NotificationList' Margin='0,4,0,6'/>
            </StackPanel>
          </Border>
        </StackPanel>

        <StackPanel x:Name='PairView'>
          <Border Style='{StaticResource Panel}'>
            <StackPanel>
              <TextBlock Style='{StaticResource Heading}' Text='Add your phone'/>
              <TextBlock x:Name='PairIntro' Style='{StaticResource Note}'/>
              <WrapPanel Margin='0,0,0,6'>
                <Button x:Name='GetAppButton' Style='{StaticResource Secondary}' Margin='0,0,8,8' Content='Get Duet for Android'/>
                <Button x:Name='BluetoothSettingsButton' Style='{StaticResource Quiet}' Margin='0,0,8,8' Content='Bluetooth settings'/>
              </WrapPanel>
            </StackPanel>
          </Border>
          <Border x:Name='FoundPanel' Style='{StaticResource Panel}'>
            <StackPanel>
              <TextBlock Style='{StaticResource Heading}' Text='Phones nearby'/>
              <TextBlock x:Name='Searching' Style='{StaticResource Note}' Text='Looking for phones running Duet…'/>
              <StackPanel x:Name='FoundList' Margin='0,4,0,0'/>
            </StackPanel>
          </Border>
          <Border x:Name='CodePanel' Style='{StaticResource Panel}'>
            <StackPanel>
              <TextBlock x:Name='CodeTitle' Style='{StaticResource Heading}'/>
              <TextBlock x:Name='PairCode' FontFamily='Cascadia Mono, Consolas' FontSize='36' FontWeight='SemiBold' Margin='0,6,0,8'/>
              <TextBlock x:Name='CodeHint' Style='{StaticResource Note}'/>
              <Button x:Name='CancelPairButton' Style='{StaticResource Secondary}' HorizontalAlignment='Left' Margin='0,0,0,14' Content='Cancel'/>
            </StackPanel>
          </Border>
        </StackPanel>

        <StackPanel x:Name='SettingsView'>
          <Border Style='{StaticResource Panel}'>
            <StackPanel>
              <TextBlock Style='{StaticResource Heading}' Text='General' Margin='0,0,0,14'/>
              <DockPanel Style='{StaticResource Row}'>
                <ToggleButton x:Name='StartupSwitch' DockPanel.Dock='Right' Style='{StaticResource Switch}' Margin='12,0,0,0' AutomationProperties.Name='Start Duet when I sign in'/>
                <TextBlock Style='{StaticResource Label}' TextWrapping='Wrap' Text='Start Duet when I sign in'/>
              </DockPanel>
              <DockPanel Style='{StaticResource Row}'>
                <ToggleButton x:Name='LockSwitch' DockPanel.Dock='Right' Style='{StaticResource Switch}' Margin='12,0,0,0' AutomationProperties.Name='Stop streaming when this PC locks or sleeps'/>
                <TextBlock Style='{StaticResource Label}' TextWrapping='Wrap' Text='Stop streaming when this PC locks or sleeps'/>
              </DockPanel>
              <DockPanel Style='{StaticResource Row}'>
                <ToggleButton x:Name='NotificationsSwitch' DockPanel.Dock='Right' Style='{StaticResource Switch}' Margin='12,0,0,0' AutomationProperties.Name='Show phone notifications'/>
                <TextBlock Style='{StaticResource Label}' TextWrapping='Wrap' Text='Show phone notifications'/>
              </DockPanel>
            </StackPanel>
          </Border>
          <Border Style='{StaticResource Panel}'>
            <StackPanel>
              <TextBlock Style='{StaticResource Heading}' Text='Connection'/>
              <TextBlock x:Name='ConnectNote' Style='{StaticResource Note}'/>
              <DockPanel Style='{StaticResource Row}'>
                <Border DockPanel.Dock='Right' Style='{StaticResource Segments}'><StackPanel x:Name='ConnectOptions' Orientation='Horizontal'/></Border>
                <TextBlock Style='{StaticResource Label}' Text='Connect over'/>
              </DockPanel>
            </StackPanel>
          </Border>
          <Border Style='{StaticResource Panel}'>
            <StackPanel>
              <TextBlock Style='{StaticResource Heading}' Text='Screen mirroring'/>
              <TextBlock Style='{StaticResource Note}' Text='Higher settings need a USB cable or a strong 5 GHz Wi-Fi signal. Changes apply straight away, restarting a running stream.'/>
              <DockPanel Style='{StaticResource Row}'>
                <Border DockPanel.Dock='Right' Style='{StaticResource Segments}'><StackPanel x:Name='BitrateOptions' Orientation='Horizontal'/></Border>
                <TextBlock Style='{StaticResource Label}' Text='Quality'/>
              </DockPanel>
              <DockPanel Style='{StaticResource Row}'>
                <Border DockPanel.Dock='Right' Style='{StaticResource Segments}'><StackPanel x:Name='FpsOptions' Orientation='Horizontal'/></Border>
                <TextBlock Style='{StaticResource Label}' Text='Frame rate'/>
              </DockPanel>
              <DockPanel Style='{StaticResource Row}'>
                <Border DockPanel.Dock='Right' Style='{StaticResource Segments}'><StackPanel x:Name='SizeOptions' Orientation='Horizontal'/></Border>
                <TextBlock Style='{StaticResource Label}' Text='Resolution'/>
              </DockPanel>
              <DockPanel Style='{StaticResource Row}'>
                <ToggleButton x:Name='ScreenOffSwitch' DockPanel.Dock='Right' Style='{StaticResource Switch}' Margin='12,0,0,0' AutomationProperties.Name='Turn the phone screen off while mirroring'/>
                <TextBlock Style='{StaticResource Label}' TextWrapping='Wrap' Text='Turn the phone screen off while mirroring'/>
              </DockPanel>
            </StackPanel>
          </Border>
          <Border Style='{StaticResource Panel}'>
            <StackPanel>
              <TextBlock Style='{StaticResource Heading}' Text='Audio'/>
              <TextBlock x:Name='AudioNote' Style='{StaticResource Note}'/>
              <DockPanel Style='{StaticResource Row}'>
                <Border DockPanel.Dock='Right' Style='{StaticResource Segments}'><StackPanel x:Name='AudioOverOptions' Orientation='Horizontal'/></Border>
                <TextBlock Style='{StaticResource Label}' Text='Play audio over'/>
              </DockPanel>
              <DockPanel Style='{StaticResource Row}'>
                <Border DockPanel.Dock='Right' Style='{StaticResource Segments}'><StackPanel x:Name='BufferOptions' Orientation='Horizontal'/></Border>
                <TextBlock Style='{StaticResource Label}' Text='Audio delay'/>
              </DockPanel>
            </StackPanel>
          </Border>
          <Border Style='{StaticResource Panel}'>
            <StackPanel>
              <TextBlock Style='{StaticResource Heading}' Text='Phone'/>
              <TextBlock x:Name='PairedText' Style='{StaticResource Note}'/>
              <WrapPanel Margin='0,0,0,6'>
                <Button x:Name='PairOtherButton' Style='{StaticResource Secondary}' Margin='0,0,8,8' Content='Pair a different phone'/>
                <Button x:Name='ForgetButton' Style='{StaticResource Danger}' Margin='0,0,8,8' Content='Forget this phone'/>
              </WrapPanel>
            </StackPanel>
          </Border>
          <Border Style='{StaticResource Panel}'>
            <StackPanel>
              <TextBlock Style='{StaticResource Heading}' Text='About'/>
              <TextBlock x:Name='AboutText' Style='{StaticResource Note}'/>
              <WrapPanel Margin='0,0,0,6'>
                <Button x:Name='LogsButton' Style='{StaticResource Secondary}' Margin='0,0,8,8' Content='Open logs folder'/>
                <Button x:Name='ReleasesButton' Style='{StaticResource Secondary}' Margin='0,0,8,8' Content='Releases'/>
              </WrapPanel>
            </StackPanel>
          </Border>
        </StackPanel>

        <StackPanel x:Name='SetupView'>
          <Border Style='{StaticResource Panel}'>
            <StackPanel>
              <TextBlock Style='{StaticResource Heading}' Text='Set up streaming'/>
              <TextBlock Style='{StaticResource Note}' Text='Duet streams through Android&apos;s wireless debugging for the lowest delay and full quality. Do these once on your phone; each step ticks off by itself.'/>
              <StackPanel x:Name='SetupSteps' Margin='0,4,0,4'/>
              <TextBlock Style='{StaticResource Label}' Text='Wi-Fi pairing code' Margin='0,0,0,6'/>
              <DockPanel Style='{StaticResource Row}'>
                <Button x:Name='AdbPairButton' DockPanel.Dock='Right' Style='{StaticResource Primary}' Margin='10,0,0,0'/>
                <TextBox x:Name='AdbCode' Style='{StaticResource Input}' MaxLength='6' AutomationProperties.Name='Wi-Fi pairing code'/>
              </DockPanel>
              <TextBlock x:Name='AdbPairError' Foreground='#F2A09A'>
                <TextBlock.Style>
                  <Style TargetType='TextBlock' BasedOn='{StaticResource Note}'>
                    <Style.Triggers><Trigger Property='Text' Value=''><Setter Property='Visibility' Value='Collapsed'/></Trigger></Style.Triggers>
                  </Style>
                </TextBlock.Style>
              </TextBlock>
            </StackPanel>
          </Border>
        </StackPanel>
      </Grid>
    </ScrollViewer>
  </DockPanel>
</Border>";

        static readonly SolidColorBrush Live = Frozen(0x46, 0xB9, 0x7A);
        static readonly SolidColorBrush Wip = Frozen(0xD7, 0xA5, 0x4A);
        static readonly SolidColorBrush Muted = Frozen(0x8B, 0x8B, 0x95);
        static readonly SolidColorBrush LineSoft = Frozen(0x1C, 0x1C, 0x21);

        readonly PhoneLink link;
        readonly Features features;
        readonly FrameworkElement root;
        View view = View.Home;
        bool pairingAdb;

        public MainWindow(PhoneLink link, Features features)
        {
            this.link = link;
            this.features = features;
            Title = "Duet";
            Width = 440;
            Height = 700;
            MinWidth = 400;
            MinHeight = 420;
            Background = new SolidColorBrush(Color.FromRgb(0x0C, 0x0C, 0x0E));
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            using (var stream = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("app.ico"))
                Icon = BitmapFrame.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            root = (FrameworkElement)XamlReader.Parse(Layout);
            Content = root;
            using (var stream = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("app.ico"))
                Find<Image>("HeaderMark").Source = new IconBitmapDecoder(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames.OrderByDescending(f => f.PixelWidth).First();
            AllowDrop = true;
            Drop += (s, e) =>
            {
                if (e.Data.GetData(DataFormats.FileDrop) is string[] files) features.Files.SendFiles(files);
            };
            SourceInitialized += (s, e) =>
            {
                var dark = 1;
                DwmSetWindowAttribute(new WindowInteropHelper(this).Handle, 20, ref dark, sizeof(int));
            };
            Wire();
            link.Changed += Render;
            foreach (var feature in features.All) feature.Changed += Render;
            link.Paired += ShowHome;
            Closed += (s, e) =>
            {
                link.Changed -= Render;
                foreach (var feature in features.All) feature.Changed -= Render;
                link.Paired -= ShowHome;
                link.AddingPhone = false;
            };
            Render();
        }

        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

        static SolidColorBrush Frozen(byte r, byte g, byte b)
        {
            var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
            brush.Freeze();
            return brush;
        }

        T Find<T>(string name) where T : class => root.FindName(name) as T;

        void On(string button, Action action) => Find<Button>(button).Click += (s, e) => action();

        void Wire()
        {
            On("HeaderButton", () => Show(view == View.Home || (view == View.Pair && link.Phone == null) ? View.Settings : View.Home));
            On("AudioButton", () => Toggle(StreamMode.Audio));
            On("ScreenButton", () => Toggle(StreamMode.Screen));
            On("RingButton", features.Ring.Ring);
            On("ClipboardButton", features.Clipboard.SendClipboard);
            On("FilesButton", () =>
            {
                var dialog = new Microsoft.Win32.OpenFileDialog { Multiselect = true, Title = "Send files to " + link.Phone?.Name };
                if (dialog.ShowDialog(this) == true) features.Files.SendFiles(dialog.FileNames);
            });
            On("ClearButton", features.Notifications.Clear);
            On("GetAppButton", () => Process.Start(AppInfo.ReleasesUrl));
            On("BluetoothSettingsButton", () => Process.Start("ms-settings:bluetooth"));
            On("BluetoothAudioButton", () => Find<StackPanel>("AudioOverOptions").Children.OfType<RadioButton>().Last().IsChecked = true);
            On("CancelPairButton", link.CancelPairing);
            On("PairOtherButton", () => Show(View.Pair));
            On("ForgetButton", () =>
            {
                if (MessageBox.Show(this, "Forget " + link.Phone?.Name + "? You can pair it again later.", "Duet", MessageBoxButton.OKCancel) == MessageBoxResult.OK) link.Forget();
            });
            On("LogsButton", () => { System.IO.Directory.CreateDirectory(Log.LogsDir); Process.Start("explorer.exe", "\"" + Log.LogsDir + "\""); });
            On("ReleasesButton", () => Process.Start(AppInfo.ReleasesUrl));
            On("AdbPairButton", PairWirelessDebugging);
            On("LinkButton", () => { if (link.State == LinkState.Disconnected) link.Reconnect(); else link.Disconnect(); });
            On("SetupButton", SetUpStreaming);
            Find<TextBox>("AdbCode").KeyDown += (s, e) => { if (e.Key == System.Windows.Input.Key.Enter) PairWirelessDebugging(); };

            var settings = link.Settings;
            Switch("StartupSwitch", StartupShortcut.Exists, on => { if (on) StartupShortcut.Create(); else StartupShortcut.Remove(); });
            Switch("LockSwitch", settings.StopOnLock, on => { settings.StopOnLock = on; settings.Save(); });
            Switch("NotificationsSwitch", settings.MirrorNotifications, on => { settings.MirrorNotifications = on; settings.Save(); });
            Switch("CameraSwitch", settings.CameraEnabled, on => { settings.CameraEnabled = on; settings.Save(); features.Camera.ApplyEnabled(); });
            Switch("ScreenOffSwitch", settings.TurnScreenOff, on => { settings.TurnScreenOff = on; settings.Save(); features.Streaming.ApplyStreamSettings(false, true); });
            Options("BitrateOptions", new[] { Tuple.Create("8 Mbps", 8), Tuple.Create("16 Mbps", 16), Tuple.Create("24 Mbps", 24) }, settings.VideoBitrateMbps, v => { settings.VideoBitrateMbps = v; settings.Save(); features.Streaming.ApplyStreamSettings(false, true); });
            Options("FpsOptions", new[] { Tuple.Create("60", 60), Tuple.Create("120", 120), Tuple.Create("Phone max", 0) }, settings.FrameRateLimit, v => { settings.FrameRateLimit = v; settings.Save(); features.Streaming.ApplyStreamSettings(false, true); });
            Options("SizeOptions", new[] { Tuple.Create("Full", 0), Tuple.Create("1920", 1920), Tuple.Create("1280", 1280) }, settings.MaxSize, v => { settings.MaxSize = v; settings.Save(); features.Streaming.ApplyStreamSettings(false, true); });
            Options("BufferOptions", new[] { Tuple.Create("50 ms", 50), Tuple.Create("100 ms", 100), Tuple.Create("200 ms", 200) }, settings.AudioDelayMs, v => { settings.AudioDelayMs = v; settings.Save(); features.Streaming.ApplyStreamSettings(!features.Streaming.AudioViaBluetooth, true); });
            Options("ConnectOptions", new[] { Tuple.Create("Auto", (int)ConnectOver.Auto), Tuple.Create("Wi-Fi", (int)ConnectOver.WiFi), Tuple.Create("Bluetooth", (int)ConnectOver.Bluetooth) }, (int)settings.ConnectOver, v => { settings.ConnectOver = (ConnectOver)v; settings.Save(); link.ApplyConnectOver(); });
            Options("AudioOverOptions", new[] { Tuple.Create("Wi-Fi or USB", (int)AudioOver.WiFiOrUsb), Tuple.Create("Bluetooth", (int)AudioOver.Bluetooth) }, (int)settings.AudioOver, v => { settings.AudioOver = (AudioOver)v; settings.Save(); features.Streaming.ApplyStreamSettings(true, false); Render(); });
            Options("FacingOptions", new[] { Tuple.Create("Back", (int)CameraFacing.Back), Tuple.Create("Front", (int)CameraFacing.Front) }, (int)settings.CameraFacing, v => { settings.CameraFacing = (CameraFacing)v; settings.Save(); features.Camera.ApplyFacing(); });
        }

        void Switch(string name, bool initial, Action<bool> changed)
        {
            var toggle = Find<ToggleButton>(name);
            toggle.IsChecked = initial;
            toggle.Click += (s, e) => changed(toggle.IsChecked == true);
        }

        void Options(string panelName, Tuple<string, int>[] options, int current, Action<int> picked)
        {
            var panel = Find<StackPanel>(panelName);
            foreach (var option in options)
            {
                var radio = new RadioButton { Content = option.Item1, GroupName = panelName, IsChecked = option.Item2 == current, Style = (Style)root.FindResource("Segment") };
                var value = option.Item2;
                radio.Checked += (s, e) => picked(value);
                panel.Children.Add(radio);
            }
        }

        void Toggle(StreamMode mode)
        {
            if (features.Streaming.Mode == mode) features.Streaming.StopStream(null);
            else features.Streaming.StartStream(mode);
        }

        async void PairWirelessDebugging()
        {
            var code = Find<TextBox>("AdbCode").Text.Trim();
            var error = Find<TextBlock>("AdbPairError");
            if (code.Length != 6 || !code.All(char.IsDigit))
            {
                error.Text = "Type the six digits shown on the phone.";
                return;
            }
            error.Text = "";
            pairingAdb = true;
            Render();
            var problem = await features.Streaming.PairWirelessDebuggingAsync(code);
            pairingAdb = false;
            Render();
            if (problem != null)
            {
                error.Text = problem;
                return;
            }
            Find<TextBox>("AdbCode").Text = "";
            Show(View.Home);
        }

        async void SetUpStreaming()
        {
            var button = Find<Button>("SetupButton");
            button.IsEnabled = false;
            button.Content = "Setting up…";
            var problem = await features.Streaming.SetUpStreamingAsync();
            button.IsEnabled = true;
            button.Content = "Set up streaming";
            if (problem == null) return;
            Find<TextBlock>("AdbPairError").Text = problem;
            Show(View.Setup);
        }

        public void ShowStreamingSetup() => Show(View.Setup);

        void ShowHome() => Show(View.Home);

        void Show(View next)
        {
            view = next;
            Render();
        }

        void Render()
        {
            var phone = link.Phone;
            var shown = phone == null && view == View.Home ? View.Pair : view;
            link.AddingPhone = shown == View.Pair;
            Find<StackPanel>("HomeView").Visibility = shown == View.Home ? Visibility.Visible : Visibility.Collapsed;
            Find<StackPanel>("PairView").Visibility = shown == View.Pair ? Visibility.Visible : Visibility.Collapsed;
            Find<StackPanel>("SettingsView").Visibility = shown == View.Settings ? Visibility.Visible : Visibility.Collapsed;
            Find<StackPanel>("SetupView").Visibility = shown == View.Setup ? Visibility.Visible : Visibility.Collapsed;
            Find<TextBlock>("HeaderTitle").Text = shown == View.Settings ? "Settings" : shown == View.Setup ? "Streaming" : shown == View.Pair ? "Pair a phone" : "Duet";
            Find<Button>("HeaderButton").Content = shown == View.Home || (shown == View.Pair && phone == null) ? "Settings" : "Back";
            if (shown == View.Home) RenderHome(phone);
            if (shown == View.Pair) RenderPair();
            if (shown == View.Settings) RenderSettings(phone);
            if (shown == View.Setup) RenderSetup();
        }

        void RenderHome(PairedPhone phone)
        {
            var connected = link.State == LinkState.Connected;
            Find<TextBlock>("PhoneName").Text = phone.Name;
            Find<TextBlock>("PhoneDetails").Text = string.Join(" · ", new[] { phone.Model, link.AndroidVersion != null ? "Android " + link.AndroidVersion : null }.Where(p => !string.IsNullOrEmpty(p)));
            Find<TextBlock>("Battery").Text = connected && features.Battery.Level != null ? (features.Battery.Charging ? "charging · " : "") + features.Battery.Level + "%" : "";
            var disconnected = link.State == LinkState.Disconnected;
            var tone = connected ? Live : disconnected ? Muted : Wip;
            Find<Ellipse>("StatusDot").Fill = tone;
            Find<TextBlock>("StatusText").Foreground = tone;
            Find<Border>("StatusBadge").BorderBrush = new SolidColorBrush(Color.FromArgb(0x66, tone.Color.R, tone.Color.G, tone.Color.B));
            Find<TextBlock>("StatusText").Text = connected ? "Connected · " + (link.OverBluetooth ? "Bluetooth" : "Wi-Fi") : disconnected ? "Disconnected" : link.State == LinkState.Connecting ? "Connecting…" : "Looking for your phone";
            var linkButton = Find<Button>("LinkButton");
            linkButton.Style = (Style)root.FindResource(disconnected ? "Primary" : "Quiet");
            linkButton.Content = disconnected ? "Connect" : "Disconnect";
            linkButton.Margin = new Thickness(8, 0, disconnected ? 0 : -12, 0);
            Find<Border>("SetupPanel").Visibility = connected && !link.OverBluetooth && !features.Streaming.StreamingReady && link.Settings.AudioOver != AudioOver.Bluetooth ? Visibility.Visible : Visibility.Collapsed;
            Find<Button>("BluetoothAudioButton").Visibility = BluetoothAudio.Supported && link.BluetoothRadio != BluetoothRadio.Missing ? Visibility.Visible : Visibility.Collapsed;

            var mode = features.Streaming.Mode;
            Find<TextBlock>("StreamHint").Text = disconnected ? "Duet stays disconnected until you connect again, here or on the phone."
                : !connected ? "Streaming is available once your phone is connected."
                : mode == StreamMode.Connecting ? "Connecting to your phone…"
                : mode == StreamMode.Audio && features.Streaming.AudioViaBluetooth ? "Playing your phone's audio here over Bluetooth. The phone itself goes quiet because its sound is on this PC."
                : mode == StreamMode.Audio ? "Playing your phone's audio here. The phone itself stays silent."
                : mode == StreamMode.Screen ? "Mirroring your phone with sound. Close the mirror window or press Stop to end."
                : link.OverBluetooth ? "Connected over Bluetooth, so audio plays over Bluetooth. Mirroring the screen needs a USB cable or Wi-Fi."
                : "Play your phone's audio on this PC, or mirror its screen with sound.";
            StreamButton("AudioButton", mode == StreamMode.Audio, "Stop audio", "Play audio", connected && mode != StreamMode.Connecting);
            StreamButton("ScreenButton", mode == StreamMode.Screen, "Stop mirroring", "Mirror screen", connected && mode != StreamMode.Connecting);
            Find<Border>("ActionsPanel").IsEnabled = connected;
            Find<TextBlock>("CameraStatus").Text = CameraStatus();
            foreach (var segment in Find<StackPanel>("FacingOptions").Children.OfType<RadioButton>()) segment.IsEnabled = features.Camera.Facings == null || features.Camera.Facings.Contains(((string)segment.Content).ToLowerInvariant());
            Find<Button>("RingButton").Content = features.Ring.Ringing ? "Stop ringing" : "Ring phone";

            var list = Find<StackPanel>("NotificationList");
            list.Children.Clear();
            foreach (var notification in features.Notifications.Items) list.Children.Add(NotificationRow(notification));
            if (list.Children.Count > 0) ((Border)list.Children[list.Children.Count - 1]).BorderThickness = new Thickness(0);
            var empty = Find<TextBlock>("NoNotifications");
            empty.Visibility = features.Notifications.Items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            empty.Text = link.Settings.MirrorNotifications ? "Notifications from your phone show up here." : "Showing phone notifications is off in Settings.";
            Find<Button>("ClearButton").Visibility = features.Notifications.Items.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        }

        string CameraStatus()
        {
            var camera = features.Camera;
            switch (camera.State)
            {
                case CameraState.Off: return "The Duet camera is off.";
                case CameraState.Unavailable:
                    return camera.Detail == "needs-windows-11" ? "Using your phone as a camera needs Windows 11."
                        : camera.Detail == "not-registered" ? "The Duet camera isn't installed on this PC. Reinstall Duet to add it."
                        : camera.Detail == "native-missing" ? "Duet's camera component is missing. Reinstall Duet."
                        : camera.Detail == "in-use" ? "Duet for another person signed in to this PC is using the camera."
                        : "Windows couldn't start the Duet camera. The logs folder has the details.";
                case CameraState.NoPhone:
                    return camera.Detail == "needs-wifi" ? "An app is using the Duet camera. Your phone's camera needs Wi-Fi, and it's connected over Bluetooth."
                        : "An app is using the Duet camera. Connect your phone to show its camera.";
                case CameraState.Starting: return "Starting your phone's camera…";
                case CameraState.WaitingOnPhone:
                    return camera.Detail == "tap" ? "Tap the Duet notification on your phone to start the camera."
                        : camera.Detail == "permission" ? "Allow camera access for Duet on your phone."
                        : "Waiting for your phone…";
                case CameraState.Streaming: return "Apps on this PC see your phone's " + camera.FacingInUse + " camera.";
                case CameraState.Interrupted:
                    return camera.Detail == "declined" ? "Your phone declined the camera. Close and reopen the camera in the app to try again."
                        : "Your phone's camera stopped (" + camera.Detail + "). Duet tries again shortly.";
                default: return "Pick Duet as the camera in any app to use your phone's camera.";
            }
        }

        void StreamButton(string name, bool active, string activeText, string idleText, bool enabled)        {
            var button = Find<Button>(name);
            button.Style = (Style)root.FindResource(active ? "Primary" : "Secondary");
            button.Content = active ? activeText : idleText;
            button.IsEnabled = enabled || active;
        }

        UIElement NotificationRow(PhoneNotification notification)
        {
            var panel = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
            var top = new DockPanel();
            var time = new TextBlock { Text = notification.Time.ToString(notification.Time.Date == DateTime.Today ? "HH:mm" : "d MMM"), FontSize = 11, Foreground = Muted, FontFamily = new FontFamily("Cascadia Mono, Consolas") };
            DockPanel.SetDock(time, Dock.Right);
            top.Children.Add(time);
            top.Children.Add(new TextBlock { Text = notification.App, FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = Muted, TextTrimming = TextTrimming.CharacterEllipsis });
            panel.Children.Add(top);
            if (notification.Title.Length > 0) panel.Children.Add(new TextBlock { Text = notification.Title, FontSize = 14, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 2, 0, 0) });
            if (notification.Text.Length > 0) panel.Children.Add(new TextBlock { Text = notification.Text, FontSize = 13, Foreground = Muted, TextWrapping = TextWrapping.Wrap, MaxHeight = 54, TextTrimming = TextTrimming.CharacterEllipsis });
            return new Border { BorderBrush = LineSoft, BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(0, 0, 0, 0), Margin = new Thickness(0, 0, 0, 12), Child = panel };
        }

        void RenderPair()
        {
            var pairing = link.State == LinkState.Pairing;
            var over = link.Settings.ConnectOver;
            Find<TextBlock>("PairIntro").Text = over == ConnectOver.WiFi ? "Install Duet on your Android phone and open it on the same Wi-Fi as this PC, then pick the phone below."
                : over == ConnectOver.Bluetooth ? "Install Duet on your Android phone and open it, then pick the phone below. Pair the phone with this PC in Windows Bluetooth settings first so this PC can find it."
                : "Install Duet on your Android phone and open it, then pick the phone below. This PC finds it on the same Wi-Fi, or over Bluetooth once the phone is paired with this PC in Windows.";
            Find<Button>("BluetoothSettingsButton").Visibility = over == ConnectOver.WiFi ? Visibility.Collapsed : Visibility.Visible;
            Find<Border>("FoundPanel").Visibility = pairing ? Visibility.Collapsed : Visibility.Visible;
            Find<Border>("CodePanel").Visibility = pairing ? Visibility.Visible : Visibility.Collapsed;
            if (pairing)
            {
                var name = link.PairingWith?.Name ?? "your phone";
                Find<TextBlock>("CodeTitle").Text = link.PairingCode == null ? "Connecting to " + name + "…" : "Confirm on " + name;
                Find<TextBlock>("PairCode").Text = link.PairingCode == null ? "" : link.PairingCode.Substring(0, 3) + " " + link.PairingCode.Substring(3);
                Find<TextBlock>("CodeHint").Text = link.PairingCode == null ? "" : "Check that your phone shows the same code, then tap Pair on the phone.";
                return;
            }
            var list = Find<StackPanel>("FoundList");
            list.Children.Clear();
            var candidates = link.NearbyPhones;
            Find<TextBlock>("Searching").Text = candidates.Count > 0 ? "Pick your phone to pair it."
                : link.Settings.ConnectOver == ConnectOver.Bluetooth && link.BluetoothRadio != BluetoothRadio.On ? "Turn on Bluetooth on this PC to look for phones over Bluetooth."
                : "Looking for phones running Duet…";
            foreach (var nearby in candidates)
            {
                var row = new DockPanel { Margin = new Thickness(0, 0, 0, 14) };
                var pair = new Button { Content = "Pair", Style = (Style)root.FindResource("Primary") };
                pair.Click += (s, e) => link.StartPairing(nearby);
                DockPanel.SetDock(pair, Dock.Right);
                row.Children.Add(pair);
                var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                text.Children.Add(new TextBlock { Text = nearby.Preferred.Name, FontSize = 14, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
                var routes = new[] { nearby.Preferred.Model == nearby.Preferred.Name ? null : nearby.Preferred.Model, nearby.WiFi == null ? null : "Wi-Fi · " + nearby.WiFi.Route.Host, nearby.Bluetooth == null ? null : "Bluetooth" };
                text.Children.Add(new TextBlock { Text = string.Join(" · ", routes.Where(p => !string.IsNullOrEmpty(p))), FontSize = 12, Foreground = Muted, TextWrapping = TextWrapping.Wrap });
                row.Children.Add(text);
                list.Children.Add(row);
            }
        }

        void RenderSettings(PairedPhone phone)
        {
            Find<TextBlock>("PairedText").Text = phone == null ? "No phone is paired." : "Paired with " + phone.Name + (string.IsNullOrEmpty(phone.Model) ? "" : " (" + phone.Model + ")") + ".";
            Find<Button>("ForgetButton").Visibility = phone == null ? Visibility.Collapsed : Visibility.Visible;
            Find<Button>("PairOtherButton").Content = phone == null ? "Pair a phone" : "Pair a different phone";
            Find<TextBlock>("AboutText").Text = "Duet " + AppInfo.Version + " by Project Graphite. Streaming uses scrcpy " + Engine.ScrcpyVersion + ".";
            var settings = link.Settings;
            var radio = link.BluetoothRadio;
            Find<StackPanel>("ConnectOptions").Children.OfType<RadioButton>().Last().IsEnabled = radio != BluetoothRadio.Missing;
            Find<StackPanel>("AudioOverOptions").Children.OfType<RadioButton>().Last().IsEnabled = radio != BluetoothRadio.Missing && BluetoothAudio.Supported;
            Find<TextBlock>("ConnectNote").Text = radio == BluetoothRadio.Missing ? "This PC has no Bluetooth, so Duet connects over Wi-Fi."
                : radio == BluetoothRadio.Off && settings.ConnectOver != ConnectOver.WiFi ? "Bluetooth is off on this PC. Turn it on in Windows settings so Duet can connect without Wi-Fi."
                : settings.ConnectOver == ConnectOver.WiFi ? "Duet connects only when your phone is on the same Wi-Fi as this PC."
                : settings.ConnectOver == ConnectOver.Bluetooth ? "Duet connects only over Bluetooth. Mirroring the screen then needs a USB cable."
                : "Duet uses Wi-Fi when your phone is on the same network, and Bluetooth when it isn't.";
            Find<TextBlock>("AudioNote").Text = settings.AudioOver == AudioOver.Bluetooth
                ? "No setup needed, but the sound is compressed and takes over the phone's Bluetooth audio from your earbuds. Audio delay applies only to Wi-Fi or USB."
                : "Uncompressed with the lowest delay, after the one-time streaming setup. While connected over Bluetooth, audio plays over Bluetooth anyway."
                    + (BluetoothAudio.Supported ? "" : " Bluetooth audio needs Windows 10 version 2004 or later.");
            foreach (var segment in Find<StackPanel>("BufferOptions").Children.OfType<RadioButton>()) segment.IsEnabled = settings.AudioOver != AudioOver.Bluetooth;
        }

        void RenderSetup()
        {
            var adb = features.Streaming.Adb;
            var steps = Find<StackPanel>("SetupSteps");
            steps.Children.Clear();
            SetupStep(steps, link.State == LinkState.Connected && !link.OverBluetooth, "Your phone is connected over Wi-Fi", "Open Duet on the phone and keep it on the same Wi-Fi as this PC.");
            SetupStep(steps, adb.DeveloperOptions, "Turn on Developer options", "Settings, About phone, Software information, then tap Build number seven times.");
            SetupStep(steps, adb.WirelessDebugging, "Turn on Wireless debugging", "Settings, Developer options, Wireless debugging. Allow it on this network when asked.");
            SetupStep(steps, adb.PairingPort != null, "Open Pair device with pairing code", "Tap it inside Wireless debugging and keep that screen open.");
            SetupStep(steps, false, "Type the six-digit code below", "Duet finishes the rest. You won't need to do this again.");
            Find<TextBox>("AdbCode").IsEnabled = adb.PairingPort != null && !pairingAdb;
            Find<Button>("AdbPairButton").IsEnabled = adb.PairingPort != null && !pairingAdb;
            Find<Button>("AdbPairButton").Content = pairingAdb ? "Pairing…" : "Pair";
        }

        void SetupStep(StackPanel steps, bool done, string title, string detail)
        {
            var row = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
            var mark = new Border { Width = 12, Height = 12, CornerRadius = new CornerRadius(6), Margin = new Thickness(0, 4, 12, 0), VerticalAlignment = VerticalAlignment.Top };
            if (done) mark.Background = Live;
            else
            {
                mark.BorderBrush = Muted;
                mark.BorderThickness = new Thickness(1.5);
            }
            DockPanel.SetDock(mark, Dock.Left);
            row.Children.Add(mark);
            var text = new StackPanel();
            text.Children.Add(new TextBlock { Text = title, FontSize = 14, Foreground = done ? Muted : (Brush)new SolidColorBrush(Color.FromRgb(0xE8, 0xE8, 0xEA)) });
            if (!done) text.Children.Add(new TextBlock { Text = detail, FontSize = 13, Foreground = Muted, TextWrapping = TextWrapping.Wrap });
            row.Children.Add(text);
            steps.Children.Add(row);
        }
    }
}
