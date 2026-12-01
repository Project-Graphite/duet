using System.Linq;
using System.Windows.Controls;

namespace Duet
{
    sealed class SetupView : Page
    {
        static string Row(string badge, string text, string row = null) => "<DockPanel" + (row == null ? "" : " x:Name='" + row + "'") + " Margin='0,12,0,0'><ContentControl x:Name='" + badge + "' DockPanel.Dock='Right' Style='{DynamicResource Pill}'/><TextBlock Style='{DynamicResource Body}' Text='" + text + "'/></DockPanel>";

        static string StepXaml(int number, string text, string extra = "") => @"
      <DockPanel Margin='0,16,0,0'>
        <Border x:Name='Step" + number + @"Mark' DockPanel.Dock='Left' Width='24' Height='24' CornerRadius='12' Margin='0,0,14,0' VerticalAlignment='Top' BorderThickness='1.5'>
          <TextBlock x:Name='Step" + number + @"Glyph' HorizontalAlignment='Center' VerticalAlignment='Center' FontSize='12' FontWeight='SemiBold'/>
        </Border>
        <StackPanel>
          <TextBlock Style='{DynamicResource Body}' Text='" + text + @"'/>
          <TextBlock x:Name='Step" + number + @"Text' Style='{DynamicResource Muted}'/>" + extra + @"
        </StackPanel>
      </DockPanel>";

        static readonly string Layout = ViewFrame.Xaml("Hands-free extras", @"
  <Border Style='{DynamicResource Panel}'>
    <StackPanel>
      <ContentControl x:Name='SummaryBadge' Style='{DynamicResource Pill}'/>
      <TextBlock x:Name='GrantsNote' Style='{DynamicResource Muted}' Margin='0,4,0,0'/>
      <StackPanel x:Name='AwayNotice' Margin='0,12,0,0'>
        <ContentControl x:Name='AwayBadge' Style='{DynamicResource Pill}' Foreground='{DynamicResource Warning}' Content='Needs the same network'/>
        <TextBlock Style='{DynamicResource Muted}' Margin='14,2,0,0' Text='Connect your phone and PC to the same network to use this.'/>
      </StackPanel>
      <Expander x:Name='Details' Style='{DynamicResource Disclosure}' Header='Details' Margin='0,12,0,0'>
        <StackPanel>"
            + Row("ProjectMediaBadge", "No prompt on the phone when you start")
            + Row("OverlayBadge", "Start while the phone is locked or in your pocket")
            + Row("SecureSettingsBadge", "Control the phone from this PC")
            + Row("InstallUpdatesBadge", "Update the phone app without a settings trip", "InstallUpdatesRow")
            + Row("DndAccessBadge", "Change Do Not Disturb from this PC", "DndAccessRow")
            + Row("AllFilesBadge", "Browse the phone&apos;s files from this PC", "AllFilesRow") + @"
          <TextBlock Style='{DynamicResource Muted}' Margin='0,16,0,0' Text='Optional. One USB cable, once. Without a prompt, the phone shares its screen and audio straight away. From the background, it can start while locked. Control turns on Duet&apos;s accessibility service only while the screen shows here. Everything works without these, with a tap on the phone instead.'/>
        </StackPanel>
      </Expander>
    </StackPanel>
  </Border>
  <Border x:Name='StepsCard' Style='{DynamicResource Panel}'>
    <StackPanel>
      <TextBlock Style='{DynamicResource BodyStrong}' Text='Set up with a USB cable'/>"
            + StepXaml(1, "Connect the phone with a USB cable")
            + StepXaml(2, "Allow USB debugging on the phone")
            + StepXaml(3, "Run the setup", @"
          <TextBlock x:Name='ProblemText' Style='{DynamicResource Muted}' Foreground='{DynamicResource Danger}' Margin='0,12,0,0'/>
          <Button x:Name='RunButton' Style='{DynamicResource Button}' HorizontalAlignment='Left' Margin='0,12,0,0'/>") + @"
    </StackPanel>
  </Border>
");
        readonly SetupFeature setup;

        public SetupView(PhoneLink link, SetupFeature setup) : base(link, new Feature[] { setup }, Layout)
        {
            this.setup = setup;
            On("RunButton", setup.Run);
        }

        protected override void Shown() => setup.WatchUsb(true);

        protected override void Hidden() => setup.WatchUsb(false);

        bool? wasComplete;

        public override void Render()
        {
            var away = Link.OverAway;
            Show("AwayNotice", away);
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
            var reported = new[] { grants?.ProjectMedia, grants?.Overlay, grants?.SecureSettings, grants?.InstallUpdates, grants?.DndAccess, grants?.AllFiles }.Where(on => on != null).ToList();
            Badge("SummaryBadge", grants == null ? "Not reported" : complete ? "All on" : reported.Count(on => on == true) + " of " + reported.Count + " on", complete ? "Positive" : "TextMuted");
            Text("GrantsNote", grants == null ? (Link.IsConnected ? "The phone hasn't reported these. Update Duet on it." : "Connect your phone to see these.") : "");
            Show("GrantsNote", grants == null && !away);
            Show("SummaryBadge", !away);
            Show("Details", grants != null);
            if (wasComplete != complete)
            {
                wasComplete = complete;
                Find<Expander>("Details").IsExpanded = !complete;
            }
            Show("StepsCard", !complete);
            var seen = setup.Usb == UsbState.NeedsAllow || setup.Usb == UsbState.Ready;
            Step(1, seen, !seen);
            Text("Step1Text", setup.Usb == UsbState.ToolMissing ? "Duet's setup tool is missing. Reinstall Duet."
                : seen ? "Found"
                : "Turn on USB debugging in Developer options first.");
            Step(2, setup.Usb == UsbState.Ready, seen);
            Text("Step2Text", setup.Usb == UsbState.Ready ? "Allowed" : "Tick Always allow, then tap Allow.");
            Step(3, complete, setup.Usb == UsbState.Ready);
            Text("Step3Text", setup.Usb == UsbState.Ready ? "Afterwards you can turn USB debugging off." : "After the steps above");
            var run = Find<Button>("RunButton");
            run.Content = setup.Running ? "Setting up…" : "Set up";
            run.IsEnabled = setup.Usb == UsbState.Ready && !setup.Running && !away;
            Text("ProblemText", setup.Problem ?? "");
            Show("ProblemText", setup.Problem != null);
        }

        void Grant(string badge, bool? on)
        {
            Show(badge, on != null);
            if (on != null) Badge(badge, on.Value ? "On" : "Off", on.Value ? "Positive" : "TextMuted");
        }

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
