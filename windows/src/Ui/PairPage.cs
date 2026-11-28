using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace Duet
{
    sealed class PairPage : Page
    {
        const string Layout = @"
<StackPanel>
  <TextBlock Style='{DynamicResource PageTitle}' Text='Add your phone'/>
  <TextBlock x:Name='PairIntro' Style='{DynamicResource Lead}'/>
  <TextBlock x:Name='PairProblem' Style='{DynamicResource Body}' Foreground='{DynamicResource Warning}' TextWrapping='Wrap' Margin='0,0,0,12'/>
  <Border x:Name='FoundCard' Style='{DynamicResource Panel}'>
    <StackPanel>
      <TextBlock Style='{DynamicResource Headline}' Text='Phones nearby'/>
      <ContentControl x:Name='Searching' Style='{DynamicResource Empty}'/>
      <StackPanel x:Name='FoundList' Margin='0,8,0,0'/>
    </StackPanel>
  </Border>
  <Border x:Name='CodeCard' Style='{DynamicResource Panel}'>
    <StackPanel>
      <TextBlock x:Name='CodeTitle' Style='{DynamicResource Headline}'/>
      <TextBlock x:Name='PairCode' FontFamily='Cascadia Mono, Consolas' FontSize='36' FontWeight='SemiBold' Margin='0,12,0,8'/>
      <TextBlock x:Name='CodeHint' Style='{DynamicResource Muted}'/>
      <Button x:Name='CancelPairButton' Style='{DynamicResource Button}' Margin='0,16,0,0' Content='Cancel'/>
    </StackPanel>
  </Border>
  <Border Style='{DynamicResource Panel}'>
    <StackPanel>
      <TextBlock Style='{DynamicResource Headline}' Text='Don&apos;t see your phone?'/>
      <TextBlock x:Name='HelpText' Style='{DynamicResource Muted}' Margin='0,4,0,0'/>
      <WrapPanel Margin='0,16,0,0'>
        <Button x:Name='GetAppButton' Style='{DynamicResource Button}' Margin='0,0,8,0' Content='Get Duet for Android'/>
        <Button x:Name='BluetoothSettingsButton' Style='{DynamicResource SubtleButton}' Content='Bluetooth settings'/>
      </WrapPanel>
    </StackPanel>
  </Border>
</StackPanel>";

        public PairPage(PhoneLink link) : base(link, new Feature[0], Layout)
        {
            On("CancelPairButton", link.CancelPairing);
            On("GetAppButton", () => Process.Start(AppInfo.ReleasesUrl));
            On("BluetoothSettingsButton", () => Process.Start("ms-settings:bluetooth"));
        }

        protected override void Shown() => Link.AddingPhone = true;

        protected override void Hidden() => Link.AddingPhone = false;

        public override void Render()
        {
            var pairing = Link.State == LinkState.Pairing;
            var over = Link.Settings.ConnectOver;
            Text("PairIntro", "Install Duet on your Android phone and open it. " + (over == ConnectOver.WiFi ? "Keep the phone on the same Wi-Fi as this PC."
                : over == ConnectOver.Bluetooth ? "Pair the phone with this PC in Windows Bluetooth settings first, so this PC can find it."
                : "This PC finds it on the same Wi-Fi, or over Bluetooth once the phone is paired with this PC in Windows."));
            Text("HelpText", "Check that Duet is open on the phone" + (over == ConnectOver.Bluetooth ? ", Bluetooth is on and the phone is paired with this PC." : over == ConnectOver.WiFi ? " and both are on the same Wi-Fi." : ", and that both are on the same Wi-Fi or paired over Bluetooth."));
            Show("BluetoothSettingsButton", over != ConnectOver.WiFi);
            Text("PairProblem", Link.ConnectionProblem ?? "");
            Show("PairProblem", Link.ConnectionProblem != null);
            Show("FoundCard", !pairing);
            Show("CodeCard", pairing);
            if (pairing)
            {
                var name = Link.PairingWith?.Name ?? "your phone";
                Text("CodeTitle", Link.PairingCode == null ? "Connecting to " + name + "…" : "Confirm on " + name);
                Text("PairCode", Link.PairingCode == null ? "" : Link.PairingCode.Substring(0, 3) + " " + Link.PairingCode.Substring(3));
                Show("PairCode", Link.PairingCode != null);
                Text("CodeHint", Link.PairingCode == null ? "This usually takes a few seconds." : "Check that your phone shows the same code, then tap Pair on the phone.");
                return;
            }
            var candidates = Link.NearbyPhones;
            var searching = Find<ContentControl>("Searching");
            searching.Visibility = candidates.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            var bluetoothOff = over == ConnectOver.Bluetooth && Link.BluetoothRadio != BluetoothRadio.On;
            searching.Content = bluetoothOff ? "Bluetooth is off on this PC" : "Looking for phones running Duet…";
            searching.Tag = bluetoothOff ? "Turn on Bluetooth to look for phones over Bluetooth." : "Phones show up here as soon as Duet is open on them.";
            var list = Find<StackPanel>("FoundList");
            list.Children.Clear();
            foreach (var nearby in candidates)
            {
                var row = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
                var pair = new Button { Content = "Pair", Style = Look("AccentButton"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(16, 0, 0, 0) };
                AutomationProperties.SetName(pair, "Pair " + nearby.Preferred.Name);
                pair.Click += (s, e) => Link.StartPairing(nearby);
                DockPanel.SetDock(pair, Dock.Right);
                row.Children.Add(pair);
                var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                text.Children.Add(new TextBlock { Text = nearby.Preferred.Name, Style = Look("Body"), FontWeight = FontWeights.SemiBold });
                var routes = new[] { nearby.Preferred.Model == nearby.Preferred.Name ? null : nearby.Preferred.Model, nearby.WiFi == null ? null : "Wi-Fi", nearby.Bluetooth == null ? null : "Bluetooth" };
                text.Children.Add(new TextBlock { Text = string.Join(" · ", routes.Where(part => !string.IsNullOrEmpty(part))), Style = Look("Muted") });
                row.Children.Add(text);
                list.Children.Add(row);
            }
        }
    }
}
