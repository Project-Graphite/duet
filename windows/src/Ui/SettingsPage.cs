using System;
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
  <Border Style='{StaticResource Card}'>
    <StackPanel>
      <TextBlock Style='{StaticResource CardTitle}' Text='Connect over'/>
      <Border Style='{StaticResource Segments}'><StackPanel x:Name='ConnectOptions' Orientation='Horizontal'/></Border>
      <TextBlock x:Name='ConnectNote' Style='{StaticResource Small}' Margin='0,8,0,0'/>
      <ToggleButton x:Name='LockSwitch' Style='{StaticResource ToggleRow}' Margin='0,20,0,0' Content='Stop when the PC locks or sleeps'/>
    </StackPanel>
  </Border>
  <Border Style='{StaticResource Card}'>
    <ToggleButton x:Name='StartupSwitch' Style='{StaticResource ToggleRow}' Margin='0' Content='Start Duet when I sign in'/>
  </Border>
  <StackPanel x:Name='SectionsHost'/>
  <Border Style='{StaticResource Card}'>
    <StackPanel>
      <TextBlock Style='{StaticResource CardTitle}' Text='Phone'/>
      <TextBlock x:Name='PairedText' Style='{StaticResource Small}' Margin='0,4,0,0'/>
      <WrapPanel x:Name='PhoneActions' Margin='0,16,0,0'>
        <Button x:Name='PairOtherButton' Style='{StaticResource Secondary}' Margin='0,0,8,0'/>
        <Button x:Name='ForgetButton' Style='{StaticResource Destructive}' Content='Forget this phone'/>
      </WrapPanel>
      <StackPanel x:Name='ForgetConfirm' Margin='0,16,0,0' Visibility='Collapsed'>
        <TextBlock x:Name='ForgetQuestion' Style='{StaticResource Body}'/>
        <WrapPanel Margin='0,12,0,0'>
          <Button x:Name='ForgetYesButton' Style='{StaticResource Destructive}' Margin='0,0,8,0' Content='Forget'/>
          <Button x:Name='ForgetNoButton' Style='{StaticResource Quiet}' Content='Cancel'/>
        </WrapPanel>
      </StackPanel>
    </StackPanel>
  </Border>
  <Border Style='{StaticResource Card}'>
    <Expander x:Name='Extensions' Style='{StaticResource Disclosure}' Header='Extensions'>
      <StackPanel x:Name='ExtensionsHost'>
        <TextBlock x:Name='NoExtensions' Style='{StaticResource Small}' Text='None yet.'/>
      </StackPanel>
    </Expander>
  </Border>
</StackPanel>";

        readonly Page[] hosted;

        public SettingsPage(PhoneLink link, Action pairAnother, Page[] sections, Page[] extensions) : base(link, new Feature[0], Layout)
        {
            hosted = sections.Concat(extensions).ToArray();
            foreach (var section in sections) Find<StackPanel>("SectionsHost").Children.Add(section);
            var settings = link.Settings;
            Options("ConnectOptions", "Connect over", new[] { Tuple.Create("Auto", (int)ConnectOver.Auto), Tuple.Create("Wi-Fi", (int)ConnectOver.WiFi), Tuple.Create("Bluetooth", (int)ConnectOver.Bluetooth) }, (int)settings.ConnectOver, value =>
            {
                settings.ConnectOver = (ConnectOver)value;
                settings.Save();
                link.ApplyConnectOver();
            });
            Toggle("LockSwitch", link.StopOnLock);
            Toggle("StartupSwitch", StartupShortcut.Exists, on =>
            {
                if (on) StartupShortcut.Create();
                else StartupShortcut.Remove();
            });
            On("PairOtherButton", pairAnother);
            On("ForgetButton", () => Confirming(true));
            On("ForgetNoButton", () => Confirming(false));
            On("ForgetYesButton", () =>
            {
                Confirming(false);
                link.Forget();
            });
            var host = Find<StackPanel>("ExtensionsHost");
            foreach (var extension in extensions) host.Children.Add(extension);
            Show("NoExtensions", extensions.Length == 0);
        }

        void Confirming(bool asking)
        {
            Text("ForgetQuestion", "Forget " + Link.Phone?.Name + "? You can pair it again later.");
            Show("ForgetConfirm", asking);
            Show("PhoneActions", !asking);
            if (asking) Find<Button>("ForgetNoButton").Focus();
        }

        protected override void Shown()
        {
            foreach (var page in hosted) page.Attach();
        }

        protected override void Hidden()
        {
            Confirming(false);
            foreach (var page in hosted) page.Detach();
        }

        public override void Render()
        {
            var phone = Link.Phone;
            var settings = Link.Settings;
            var radio = Link.BluetoothRadio;
            Text("PairedText", phone == null ? "No phone paired" : phone.Name + (string.IsNullOrEmpty(phone.Model) || phone.Model == phone.Name ? "" : " · " + phone.Model));
            Show("ForgetButton", phone != null);
            Find<Button>("PairOtherButton").Content = phone == null ? "Pair a phone" : "Pair a different phone";
            Allow("ConnectOptions", 2, radio != BluetoothRadio.Missing);
            Text("ConnectNote", radio == BluetoothRadio.Missing ? "This PC has no Bluetooth."
                : radio == BluetoothRadio.Off && settings.ConnectOver != ConnectOver.WiFi ? "Bluetooth is off on this PC."
                : "");
            Show("ConnectNote", radio == BluetoothRadio.Missing || (radio == BluetoothRadio.Off && settings.ConnectOver != ConnectOver.WiFi));
        }
    }
}