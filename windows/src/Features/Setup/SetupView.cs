using System.Windows.Controls;

namespace Duet
{
    sealed class SetupView : Page
    {
        const string Layout = @"
<StackPanel>
  <TextBlock Style='{StaticResource PageTitle}' Text='Hands-free extras'/>
  <TextBlock Style='{StaticResource Lead}' Text='Optional. A one-time step with a USB cable lets Duet do more without you touching the phone. Everything else works without it.'/>
  <Border Style='{StaticResource Card}'>
    <StackPanel>
      <TextBlock Style='{StaticResource CardTitle}' Text='What you get'/>
      <TextBlock x:Name='GrantsNote' Style='{StaticResource Small}' Margin='0,4,0,0'/>
      <DockPanel Margin='0,16,0,0'>
        <ContentControl x:Name='ProjectMediaBadge' DockPanel.Dock='Right' Style='{StaticResource Badge}' VerticalAlignment='Top' Margin='16,2,0,0'/>
        <StackPanel>
          <TextBlock Style='{StaticResource Body}' Text='No prompt on the phone when you start'/>
          <TextBlock Style='{StaticResource Small}' Text='Showing the screen or playing audio starts without a tap or a dialog on the phone.'/>
        </StackPanel>
      </DockPanel>
      <DockPanel Margin='0,16,0,0'>
        <ContentControl x:Name='OverlayBadge' DockPanel.Dock='Right' Style='{StaticResource Badge}' VerticalAlignment='Top' Margin='16,2,0,0'/>
        <StackPanel>
          <TextBlock Style='{StaticResource Body}' Text='Start while the phone is locked or in your pocket'/>
          <TextBlock Style='{StaticResource Small}' Text='Duet can start the screen, audio and camera from the background.'/>
        </StackPanel>
      </DockPanel>
      <DockPanel Margin='0,16,0,0'>
        <ContentControl x:Name='SecureSettingsBadge' DockPanel.Dock='Right' Style='{StaticResource Badge}' VerticalAlignment='Top' Margin='16,2,0,0'/>
        <StackPanel>
          <TextBlock Style='{StaticResource Body}' Text='Control the phone from this PC'/>
          <TextBlock Style='{StaticResource Small}' Text='Duet switches its control service on only while you show the screen, and off again afterwards.'/>
        </StackPanel>
      </DockPanel>
    </StackPanel>
  </Border>
  <Border x:Name='StepsCard' Style='{StaticResource Card}'>
    <StackPanel>
      <TextBlock Style='{StaticResource CardTitle}' Text='Set up with a USB cable'/>
      <TextBlock Style='{StaticResource Small}' Margin='0,4,0,8' Text='Takes about a minute. Each step ticks itself off.'/>
      <DockPanel Margin='0,12,0,0'>
        <Border x:Name='Step1Mark' DockPanel.Dock='Left' Width='24' Height='24' CornerRadius='12' Margin='0,0,14,0' VerticalAlignment='Top' BorderThickness='1.5'>
          <TextBlock x:Name='Step1Glyph' HorizontalAlignment='Center' VerticalAlignment='Center' FontSize='12' FontWeight='SemiBold'/>
        </Border>
        <StackPanel>
          <TextBlock Style='{StaticResource Body}' Text='Connect your phone with a USB cable'/>
          <TextBlock x:Name='Step1Text' Style='{StaticResource Small}'/>
        </StackPanel>
      </DockPanel>
      <DockPanel Margin='0,16,0,0'>
        <Border x:Name='Step2Mark' DockPanel.Dock='Left' Width='24' Height='24' CornerRadius='12' Margin='0,0,14,0' VerticalAlignment='Top' BorderThickness='1.5'>
          <TextBlock x:Name='Step2Glyph' HorizontalAlignment='Center' VerticalAlignment='Center' FontSize='12' FontWeight='SemiBold'/>
        </Border>
        <StackPanel>
          <TextBlock Style='{StaticResource Body}' Text='Allow USB debugging for this PC'/>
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
      <TextBlock Style='{StaticResource Small}' Margin='38,20,0,0' Text='When it&apos;s done, you can turn USB debugging off again. The extras stay on.'/>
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
            var complete = grants?.Complete == true;
            Text("GrantsNote", grants == null ? (Link.IsConnected ? "Duet on your phone hasn't said which of these are on yet. If this stays, update Duet on the phone." : "Connect your phone to see which of these are on.") : complete ? "All three are on for " + Link.Phone.Name + ". You can turn USB debugging off again; they stay on." : "Each one turns on after the setup below.");
            Show("StepsCard", !complete);
            var seen = setup.Usb == UsbState.NeedsAllow || setup.Usb == UsbState.Ready;
            Step(1, seen, !seen);
            Text("Step1Text", setup.Usb == UsbState.ToolMissing ? "Duet's setup tool is missing. Reinstall Duet."
                : seen ? "Duet sees your phone on the cable."
                : "First turn on USB debugging: on the phone open Settings, About phone, tap Build number seven times, then turn on Developer options, USB debugging.");
            Step(2, setup.Usb == UsbState.Ready, seen);
            Text("Step2Text", setup.Usb == UsbState.Ready ? "This PC is allowed." : "The phone asks “Allow USB debugging?”. Tick Always allow from this computer, then tap Allow.");
            Step(3, complete, setup.Usb == UsbState.Ready);
            Text("Step3Text", setup.Usb == UsbState.Ready ? "Duet sends three settings to the phone. Nothing else changes." : "Available once the steps above are done.");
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
