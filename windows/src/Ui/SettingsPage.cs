using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace Duet
{
    partial class Settings
    {
        public string Theme = "system";
    }

    sealed class SettingsPage : Page
    {
        static readonly string[] Themes = { "system", "light", "dark" };

        const string Layout = @"
<StackPanel>
  <TextBlock Style='{DynamicResource PageTitle}' Text='Settings'/>
  <Border Style='{DynamicResource Panel}'>
    <StackPanel>
      <TextBlock Style='{DynamicResource Headline}' Text='Connect over'/>
      <Border Style='{DynamicResource SegmentGroup}'><StackPanel x:Name='ConnectOptions' Orientation='Horizontal'/></Border>
      <TextBlock x:Name='ConnectNote' Style='{DynamicResource Muted}' Margin='0,8,0,0'/>
      <ToggleButton x:Name='LockSwitch' Style='{DynamicResource Switch}' Margin='0,20,0,0' Content='Stop when the PC locks or sleeps'/>
    </StackPanel>
  </Border>
  <Border Style='{DynamicResource Panel}'>
    <ToggleButton x:Name='StartupSwitch' Style='{DynamicResource Switch}' Margin='0' Content='Start Duet when I sign in'/>
  </Border>
  <Border Style='{DynamicResource Panel}'>
    <StackPanel>
      <TextBlock Style='{DynamicResource Headline}' Text='Appearance'/>
      <Border Style='{DynamicResource SegmentGroup}'><StackPanel x:Name='ThemeOptions' Orientation='Horizontal'/></Border>
    </StackPanel>
  </Border>
  <Border Style='{DynamicResource Panel}'>
    <StackPanel>
      <DockPanel>
        <Button x:Name='PopupsOffButton' DockPanel.Dock='Right' Style='{DynamicResource SubtleButton}' Content='All off' Margin='0,-8,-12,0'/>
        <TextBlock Style='{DynamicResource Headline}' Text='Pop-ups'/>
      </DockPanel>
      <TextBlock Style='{DynamicResource Muted}' Margin='0,4,0,16' Text='Duet shows no pop-ups unless you switch a kind on here. What stays off still arrives in the app, as counts on the menu and in the tray.'/>
      <StackPanel x:Name='PopupSwitches'/>
    </StackPanel>
  </Border>
  <StackPanel x:Name='SectionsHost'/>
  <Border Style='{DynamicResource Panel}'>
    <StackPanel>
      <TextBlock Style='{DynamicResource Headline}' Text='Phone'/>
      <TextBlock x:Name='PairedText' Style='{DynamicResource Muted}' Margin='0,4,0,0'/>
      <WrapPanel x:Name='PhoneActions' Margin='0,16,0,0'>
        <Button x:Name='PairOtherButton' Style='{DynamicResource Button}' Margin='0,0,8,0'/>
        <Button x:Name='ForgetButton' Style='{DynamicResource DangerButton}' Content='Forget this phone'/>
      </WrapPanel>
      <StackPanel x:Name='ForgetConfirm' Margin='0,16,0,0' Visibility='Collapsed'>
        <TextBlock x:Name='ForgetQuestion' Style='{DynamicResource Body}'/>
        <WrapPanel Margin='0,12,0,0'>
          <Button x:Name='ForgetYesButton' Style='{DynamicResource DangerButton}' Margin='0,0,8,0' Content='Forget'/>
          <Button x:Name='ForgetNoButton' Style='{DynamicResource SubtleButton}' Content='Cancel'/>
        </WrapPanel>
      </StackPanel>
    </StackPanel>
  </Border>
  <Border Style='{DynamicResource Panel}'>
    <Expander x:Name='Extensions' Style='{DynamicResource Disclosure}' Header='Extensions'>
      <StackPanel x:Name='ExtensionsHost'>
        <TextBlock x:Name='NoExtensions' Style='{DynamicResource Muted}' Text='None yet.'/>
      </StackPanel>
    </Expander>
  </Border>
</StackPanel>";

        readonly Page[] hosted;
        readonly List<Tuple<PopupKind, ToggleButton>> popupSwitches = new List<Tuple<PopupKind, ToggleButton>>();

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
            Options("ThemeOptions", "Appearance", new[] { Tuple.Create("System", 0), Tuple.Create("Light", 1), Tuple.Create("Dark", 2) }, Math.Max(0, Array.IndexOf(Themes, settings.Theme)), value =>
            {
                settings.Theme = Themes[value];
                settings.Save();
                Design.Use(settings.Theme);
            });
            Toggle("LockSwitch", link.StopOnLock);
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
                    Refresh();
                };
                Find<StackPanel>("PopupSwitches").Children.Add(toggle);
                popupSwitches.Add(Tuple.Create(kind.Item1, toggle));
            }
            On("PopupsOffButton", () =>
            {
                Popups.SetAll(settings, false);
                Refresh();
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
            foreach (var item in popupSwitches) item.Item2.IsChecked = Popups.Allows(settings, item.Item1);
            Find<Button>("PopupsOffButton").IsEnabled = !Popups.AllOff(settings);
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