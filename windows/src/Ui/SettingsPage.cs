using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace Duet
{
    sealed class SettingsPage : Page
    {
        const string Layout = @"
<StackPanel>
  <TextBlock Style='{StaticResource PageTitle}' Text='Settings'/>
  <TextBlock Style='{StaticResource Lead}' Text='How Duet connects and starts. Each feature keeps its own settings on its page.'/>
  <Border Style='{StaticResource Card}'>
    <StackPanel>
      <TextBlock Style='{StaticResource CardTitle}' Text='Connect over'/>
      <Border Style='{StaticResource Segments}'><StackPanel x:Name='ConnectOptions' Orientation='Horizontal'/></Border>
      <TextBlock x:Name='ConnectNote' Style='{StaticResource Small}' Margin='0,12,0,24'/>
      <ToggleButton x:Name='LockSwitch' Style='{StaticResource ToggleRow}' Margin='0' Content='Stop streaming when this PC locks or sleeps'
                    Tag='Anything that streams from your phone stops. Your phone stays connected.'/>
    </StackPanel>
  </Border>
  <Border Style='{StaticResource Card}'>
    <ToggleButton x:Name='StartupSwitch' Style='{StaticResource ToggleRow}' Margin='0' Content='Start Duet when I sign in'
                  Tag='Duet waits in the notification area and connects to your phone by itself.'/>
  </Border>
  <Border Style='{StaticResource Card}'>
    <StackPanel>
      <TextBlock Style='{StaticResource CardTitle}' Text='Phone'/>
      <TextBlock x:Name='PairedText' Style='{StaticResource Small}' Margin='0,4,0,0'/>
      <WrapPanel Margin='0,16,0,0'>
        <Button x:Name='PairOtherButton' Style='{StaticResource Secondary}' Margin='0,0,8,0'/>
        <Button x:Name='ForgetButton' Style='{StaticResource Destructive}' Content='Forget this phone'/>
      </WrapPanel>
    </StackPanel>
  </Border>
  <Border Style='{StaticResource Card}'>
    <StackPanel>
      <TextBlock Style='{StaticResource CardTitle}' Text='About'/>
      <TextBlock x:Name='AboutText' Style='{StaticResource Small}' Margin='0,4,0,0'/>
      <WrapPanel Margin='0,16,0,0'>
        <Button x:Name='LogsButton' Style='{StaticResource Secondary}' Margin='0,0,8,0' Content='Open the logs folder'/>
        <Button x:Name='ReleasesButton' Style='{StaticResource Quiet}' Content='Releases'/>
      </WrapPanel>
    </StackPanel>
  </Border>
</StackPanel>";

        public SettingsPage(PhoneLink link, Action pairAnother) : base(link, new Feature[0], Layout)
        {
            var settings = link.Settings;
            Options("ConnectOptions", "Connect over", new[] { Tuple.Create("Auto", (int)ConnectOver.Auto), Tuple.Create("Wi-Fi", (int)ConnectOver.WiFi), Tuple.Create("Bluetooth", (int)ConnectOver.Bluetooth) }, (int)settings.ConnectOver, value =>
            {
                settings.ConnectOver = (ConnectOver)value;
                settings.Save();
                link.ApplyConnectOver();
            });
            Toggle("LockSwitch", settings.StopOnLock, on =>
            {
                settings.StopOnLock = on;
                settings.Save();
            });
            Toggle("StartupSwitch", StartupShortcut.Exists, on =>
            {
                if (on) StartupShortcut.Create();
                else StartupShortcut.Remove();
            });
            On("PairOtherButton", pairAnother);
            On("ForgetButton", () =>
            {
                if (MessageBox.Show(Window.GetWindow(this), "Forget " + link.Phone?.Name + "? You can pair it again later.", "Duet", MessageBoxButton.OKCancel) == MessageBoxResult.OK) link.Forget();
            });
            On("LogsButton", () =>
            {
                Directory.CreateDirectory(Log.LogsDir);
                Process.Start("explorer.exe", "\"" + Log.LogsDir + "\"");
            });
            On("ReleasesButton", () => Process.Start(AppInfo.ReleasesUrl));
            Text("AboutText", "Duet " + AppInfo.Version + " by Project Graphite.");
        }

        public override void Render()
        {
            var phone = Link.Phone;
            var settings = Link.Settings;
            var radio = Link.BluetoothRadio;
            Text("PairedText", phone == null ? "No phone is paired yet." : "Paired with " + phone.Name + (string.IsNullOrEmpty(phone.Model) || phone.Model == phone.Name ? "" : " (" + phone.Model + ")") + ".");
            Show("ForgetButton", phone != null);
            Find<Button>("PairOtherButton").Content = phone == null ? "Pair a phone" : "Pair a different phone";
            Allow("ConnectOptions", 2, radio != BluetoothRadio.Missing);
            Text("ConnectNote", radio == BluetoothRadio.Missing ? "This PC has no Bluetooth, so Duet connects over Wi-Fi."
                : radio == BluetoothRadio.Off && settings.ConnectOver != ConnectOver.WiFi ? "Bluetooth is off on this PC. Turn it on in Windows settings so Duet can connect without Wi-Fi."
                : settings.ConnectOver == ConnectOver.WiFi ? "Duet connects only when your phone is on the same Wi-Fi as this PC."
                : settings.ConnectOver == ConnectOver.Bluetooth ? "Duet connects only over Bluetooth. Some features need Wi-Fi, and their pages say so."
                : "Duet uses Wi-Fi when your phone is on the same network, and Bluetooth when it isn't.");
        }
    }
}
