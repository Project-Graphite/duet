using System.Windows.Controls;

namespace Duet
{
    sealed class SetupView : Page
    {
        const string Layout = @"
<StackPanel>
  <TextBlock Style='{StaticResource PageTitle}' Text='Hands-free extras'/>
  <TextBlock Style='{StaticResource Lead}' Text='Optional. A one-time setup with a USB cable.'/>
  <Border Style='{StaticResource Card}'>
    <StackPanel>
      <TextBlock x:Name='GrantsNote' Style='{StaticResource Small}' Margin='0,0,0,8'/>
      <DockPanel Margin='0,8,0,0'>
        <ContentControl x:Name='ProjectMediaBadge' DockPanel.Dock='Right' Style='{StaticResource Badge}'/>
        <TextBlock Style='{StaticResource Body}' Text='No prompt on the phone when you start'/>
      </DockPanel>
      <DockPanel Margin='0,12,0,0'>
        <ContentControl x:Name='OverlayBadge' DockPanel.Dock='Right' Style='{StaticResource Badge}'/>
        <TextBlock Style='{StaticResource Body}' Text='Start while the phone is locked or in your pocket'/>
      </DockPanel>
      <DockPanel Margin='0,12,0,0'>
        <ContentControl x:Name='SecureSettingsBadge' DockPanel.Dock='Right' Style='{StaticResource Badge}'/>
        <TextBlock Style='{StaticResource Body}' Text='Control the phone from this PC'/>
      </DockPanel>
      <DockPanel x:Name='InstallUpdatesRow' Margin='0,12,0,0'>
        <ContentControl x:Name='InstallUpdatesBadge' DockPanel.Dock='Right' Style='{StaticResource Badge}'/>
        <TextBlock Style='{StaticResource Body}' Text='Update the phone app without a settings trip'/>
      </DockPanel>
      <Expander Style='{StaticResource Disclosure}' Header='More' Margin='0,16,0,0'>
        <TextBlock Style='{StaticResource Small}' Text='Without a prompt, the phone shares its screen and audio straight away. From the background, it can start while locked. Control turns on Duet&apos;s accessibility service only while the screen shows here. Everything works without these, with a tap on the phone instead.'/>
      </Expander>
    </StackPanel>
  </Border>
  <Border x:Name='StepsCard' Style='{StaticResource Card}'>
    <StackPanel>
      <TextBlock Style='{StaticResource CardTitle}' Text='Set up'/>
      <DockPanel Margin='0,12,0,0'>
        <Border x:Name='Step1Mark' DockPanel.Dock='Left' Width='24' Height='24' CornerRadius='12' Margin='0,0,14,0' VerticalAlignment='Top' BorderThickness='1.5'>
          <TextBlock x:Name='Step1Glyph' HorizontalAlignment='Center' VerticalAlignment='Center' FontSize='12' FontWeight='SemiBold'/>
        </Border>
        <StackPanel>
          <TextBlock Style='{StaticResource Body}' Text='Connect the phone with a USB cable'/>
          <TextBlock x:Name='Step1Text' Style='{StaticResource Small}'/>
        </StackPanel>
      </DockPanel>
      <DockPanel Margin='0,16,0,0'>
        <Border x:Name='Step2Mark' DockPanel.Dock='Left' Width='24' Height='24' CornerRadius='12' Margin='0,0,14,0' VerticalAlignment='Top' BorderThickness='1.5'>
          <TextBlock x:Name='Step2Glyph' HorizontalAlignment='Center' VerticalAlignment='Center' FontSize='12' FontWeight='SemiBold'/>
        </Border>
        <StackPanel>
          <TextBlock Style='{StaticResource Body}' Text='Allow USB debugging on the phone'/>
          <TextBlock x:Name='Step2Text' Style='{StaticResource Small}'/>
        </StackPanel>
      </DockPanel>
      <DockPanel Margin='0,16,0,0'>
        <Border x:Name='Step3Mark' DockPanel.Dock='Left' Width='24' Height='24' CornerRadius='12' Margin='0,0,14,0' VerticalAlignment='Top' BorderThickness='1.5'>
          <TextBlock x:Name='Step3Glyph' HorizontalAlignment='Center' VerticalAlignment='Center' FontSize='12' FontWeight='SemiBold'/>
        </Border>
        <StackPanel>
          <TextBlock Style='{StaticResource Body}' Text='Run the setup'/>
          <TextBlock x:Name='Step3Text' Style='{StaticResource Small}'/>
          <Button x:Name='RunButton' Style='{StaticResource Primary}' Margin='0,12,0,0'/>
          <TextBlock x:Name='ProblemText' Style='{StaticResource Small}' Foreground='{StaticResource Danger}' Margin='0,12,0,0'/>
        </StackPanel>
      </DockPanel>
      <TextBlock Style='{StaticResource Small}' Margin='38,20,0,0' Text='Afterwards you can turn USB debugging off.'/>
    </StackPanel>
  </Border>
</StackPanel>";
        readonly SetupFeature setup;

        public SetupView(PhoneLink link, SetupFeature setup) : base(link, new Feature[] { setup }, Layout)
        {
            this.setup = setup;
            On("RunButton", setup.Run);
        }

        protected override void Shown() => setup.WatchUsb(true);

        protected override void Hidden() => setup.WatchUsb(false);

        public override void Render()
        {
            var grants = Link.Grants;
            Grant("ProjectMediaBadge", grants?.ProjectMedia);
            Grant("OverlayBadge", grants?.Overlay);
            Grant("SecureSettingsBadge", grants?.SecureSettings);
            Badge("InstallUpdatesBadge", grants?.InstallUpdates == true ? "On" : "Optional", grants?.InstallUpdates == true ? "Live" : "Muted");
            Show("InstallUpdatesRow", grants?.InstallUpdates != null);
            var complete = grants?.Complete == true;
            Text("GrantsNote", grants == null ? (Link.IsConnected ? "The phone hasn't reported these. Update Duet on it." : "Connect your phone to see these.") : complete ? "All on" : "");
            Show("GrantsNote", grants == null || complete);
            Show("StepsCard", !complete);
            var seen = setup.Usb == UsbState.NeedsAllow || setup.Usb == UsbState.Ready;
            Step(1, seen, !seen);
            Text("Step1Text", setup.Usb == UsbState.ToolMissing ? "Duet's setup tool is missing. Reinstall Duet."
                : seen ? "Found"
                : "Turn on USB debugging in Developer options first.");
            Step(2, setup.Usb == UsbState.Ready, seen);
            Text("Step2Text", setup.Usb == UsbState.Ready ? "Allowed" : "Tick Always allow, then tap Allow.");
            Step(3, complete, setup.Usb == UsbState.Ready);
            Text("Step3Text", setup.Usb == UsbState.Ready ? "" : "After the steps above");
            var run = Find<Button>("RunButton");
            run.Content = setup.Running ? "Setting up…" : "Set up";
            run.IsEnabled = setup.Usb == UsbState.Ready && !setup.Running;
            Text("ProblemText", setup.Problem ?? "");
            Show("ProblemText", setup.Problem != null);
        }

        void Grant(string badge, bool? on) => Badge(badge, on == null ? "Unknown" : on.Value ? "On" : "Off", on == true ? "Live" : "Muted");

        void Step(int number, bool done, bool current)
        {
            var mark = Find<Border>("Step" + number + "Mark");
            var glyph = Find<TextBlock>("Step" + number + "Glyph");
            mark.Background = done ? Token("Live") : null;
            mark.BorderBrush = done ? Token("Live") : current ? Token("Ink") : Token("Line");
            glyph.Text = done ? "✓" : number.ToString();
            glyph.Foreground = done ? Token("OnInk") : current ? Token("Ink") : Token("Muted");
        }
    }
}
