using System.Windows.Controls;

namespace Duet
{
    sealed class SetupView : Page
    {
        static readonly string Layout = ViewFrame.Xaml("Hands-free extras", @"
  <TextBlock Style='{DynamicResource Lead}' Text='Optional. A one-time setup with a USB cable.'/>
  <Border Style='{DynamicResource Panel}'>
    <StackPanel>
      <TextBlock x:Name='GrantsNote' Style='{DynamicResource Muted}' Margin='0,0,0,8'/>
      <DockPanel Margin='0,8,0,0'>
        <ContentControl x:Name='ProjectMediaBadge' DockPanel.Dock='Right' Style='{DynamicResource Pill}'/>
        <TextBlock Style='{DynamicResource Body}' Text='No prompt on the phone when you start'/>
      </DockPanel>
      <DockPanel Margin='0,12,0,0'>
        <ContentControl x:Name='OverlayBadge' DockPanel.Dock='Right' Style='{DynamicResource Pill}'/>
        <TextBlock Style='{DynamicResource Body}' Text='Start while the phone is locked or in your pocket'/>
      </DockPanel>
      <DockPanel Margin='0,12,0,0'>
        <ContentControl x:Name='SecureSettingsBadge' DockPanel.Dock='Right' Style='{DynamicResource Pill}'/>
        <TextBlock Style='{DynamicResource Body}' Text='Control the phone from this PC'/>
      </DockPanel>
      <DockPanel x:Name='InstallUpdatesRow' Margin='0,12,0,0'>
        <ContentControl x:Name='InstallUpdatesBadge' DockPanel.Dock='Right' Style='{DynamicResource Pill}'/>
        <TextBlock Style='{DynamicResource Body}' Text='Update the phone app without a settings trip'/>
      </DockPanel>
      <DockPanel x:Name='DndAccessRow' Margin='0,12,0,0'>
        <ContentControl x:Name='DndAccessBadge' DockPanel.Dock='Right' Style='{DynamicResource Pill}'/>
        <TextBlock Style='{DynamicResource Body}' Text='Change Do Not Disturb from this PC'/>
      </DockPanel>
      <DockPanel x:Name='AllFilesRow' Margin='0,12,0,0'>
        <ContentControl x:Name='AllFilesBadge' DockPanel.Dock='Right' Style='{DynamicResource Pill}'/>
        <TextBlock Style='{DynamicResource Body}' Text='Browse the phone&apos;s files from this PC'/>
      </DockPanel>
      <Expander Style='{DynamicResource Disclosure}' Header='More' Margin='0,16,0,0'>
        <TextBlock Style='{DynamicResource Muted}' Text='Without a prompt, the phone shares its screen and audio straight away. From the background, it can start while locked. Control turns on Duet&apos;s accessibility service only while the screen shows here. Everything works without these, with a tap on the phone instead.'/>
      </Expander>
    </StackPanel>
  </Border>
  <Border x:Name='StepsCard' Style='{DynamicResource Panel}'>
    <StackPanel>
      <TextBlock Style='{DynamicResource Headline}' Text='Set up'/>
      <DockPanel Margin='0,12,0,0'>
        <Border x:Name='Step1Mark' DockPanel.Dock='Left' Width='24' Height='24' CornerRadius='12' Margin='0,0,14,0' VerticalAlignment='Top' BorderThickness='1.5'>
          <TextBlock x:Name='Step1Glyph' HorizontalAlignment='Center' VerticalAlignment='Center' FontSize='12' FontWeight='SemiBold'/>
        </Border>
        <StackPanel>
          <TextBlock Style='{DynamicResource Body}' Text='Connect the phone with a USB cable'/>
          <TextBlock x:Name='Step1Text' Style='{DynamicResource Muted}'/>
        </StackPanel>
      </DockPanel>
      <DockPanel Margin='0,16,0,0'>
        <Border x:Name='Step2Mark' DockPanel.Dock='Left' Width='24' Height='24' CornerRadius='12' Margin='0,0,14,0' VerticalAlignment='Top' BorderThickness='1.5'>
          <TextBlock x:Name='Step2Glyph' HorizontalAlignment='Center' VerticalAlignment='Center' FontSize='12' FontWeight='SemiBold'/>
        </Border>
        <StackPanel>
          <TextBlock Style='{DynamicResource Body}' Text='Allow USB debugging on the phone'/>
          <TextBlock x:Name='Step2Text' Style='{DynamicResource Muted}'/>
        </StackPanel>
      </DockPanel>
      <DockPanel Margin='0,16,0,0'>
        <Border x:Name='Step3Mark' DockPanel.Dock='Left' Width='24' Height='24' CornerRadius='12' Margin='0,0,14,0' VerticalAlignment='Top' BorderThickness='1.5'>
          <TextBlock x:Name='Step3Glyph' HorizontalAlignment='Center' VerticalAlignment='Center' FontSize='12' FontWeight='SemiBold'/>
        </Border>
        <StackPanel>
          <TextBlock Style='{DynamicResource Body}' Text='Run the setup'/>
          <TextBlock x:Name='Step3Text' Style='{DynamicResource Muted}'/>
          <TextBlock x:Name='ProblemText' Style='{DynamicResource Muted}' Foreground='{DynamicResource Danger}' Margin='0,12,0,0'/>
        </StackPanel>
      </DockPanel>
      <TextBlock Style='{DynamicResource Muted}' Margin='38,20,0,0' Text='Afterwards you can turn USB debugging off.'/>
    </StackPanel>
  </Border>
", "RunButton");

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
            if (!RequireLocal())
            {
                Show("RunButton", false);
                return;
            }
            var grants = Link.Grants;
            Grant("ProjectMediaBadge", grants?.ProjectMedia);
            Grant("OverlayBadge", grants?.Overlay);
            Grant("SecureSettingsBadge", grants?.SecureSettings);
            Badge("InstallUpdatesBadge", grants?.InstallUpdates == true ? "On" : "Optional", grants?.InstallUpdates == true ? "Positive" : "TextMuted");
            Show("InstallUpdatesRow", grants?.InstallUpdates != null);
            Badge("DndAccessBadge", grants?.DndAccess == true ? "On" : "Optional", grants?.DndAccess == true ? "Positive" : "TextMuted");
            Show("DndAccessRow", grants?.DndAccess != null);
            Badge("AllFilesBadge", grants?.AllFiles == true ? "On" : "Optional", grants?.AllFiles == true ? "Positive" : "TextMuted");
            Show("AllFilesRow", grants?.AllFiles != null);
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
            Show("RunButton", !complete);
            Text("ProblemText", setup.Problem ?? "");
            Show("ProblemText", setup.Problem != null);
        }

        void Grant(string badge, bool? on) => Badge(badge, on == null ? "Unknown" : on.Value ? "On" : "Off", on == true ? "Positive" : "TextMuted");

        void Step(int number, bool done, bool current)
        {
            var mark = Find<Border>("Step" + number + "Mark");
            var glyph = Find<TextBlock>("Step" + number + "Glyph");
            mark.Background = done ? Token("Positive") : null;
            mark.BorderBrush = done ? Token("Positive") : current ? Token("Text") : Token("Outline");
            glyph.Text = done ? "✓" : number.ToString();
            glyph.Foreground = done ? Token("OnAccent") : current ? Token("Text") : Token("TextMuted");
        }
    }
}
