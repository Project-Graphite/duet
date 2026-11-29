using System.Windows.Controls;

namespace Duet
{
    sealed class UpdateAbout : Page
    {
        const string Layout = @"
<Border Style='{DynamicResource Panel}'>
  <StackPanel>
    <TextBlock x:Name='UpdateState' Style='{DynamicResource Headline}'/>
    <TextBlock x:Name='UpdateResult' Style='{DynamicResource Muted}' Margin='0,4,0,0'/>
    <Expander x:Name='NotesDisclosure' Style='{DynamicResource Disclosure}' Header='Release notes' Margin='0,12,0,0'>
      <TextBlock x:Name='UpdateNotes' Style='{DynamicResource Muted}'/>
    </Expander>
    <WrapPanel Margin='0,16,0,0'>
      <Button x:Name='InstallButton' Style='{DynamicResource AccentButton}' Margin='0,0,8,0' Content='Install and restart'/>
      <Button x:Name='CheckButton' Style='{DynamicResource Button}' Content='Check now'/>
    </WrapPanel>
  </StackPanel>
</Border>";

        readonly UpdateFeature updates;

        public UpdateAbout(PhoneLink link, UpdateFeature updates) : base(link, new Feature[] { updates }, Layout)
        {
            this.updates = updates;
            On("InstallButton", updates.Install);
            On("CheckButton", updates.Check);
        }

        public override void Render()
        {
            var ready = !Link.OverRelay && updates.State == UpdateState.Ready;
            Text("UpdateState", updates.Summary);
            Text("UpdateResult", updates.ResultLine ?? "");
            Show("UpdateResult", !Link.OverRelay && updates.ResultLine != null);
            Find<TextBlock>("UpdateResult").SetResourceReference(TextBlock.ForegroundProperty, updates.ResultFailed ? "Danger" : "TextMuted");
            Text("UpdateNotes", ready ? updates.Notes : "");
            Show("NotesDisclosure", ready && !string.IsNullOrEmpty(updates.Notes));
            Show("InstallButton", ready);
            Find<Button>("CheckButton").IsEnabled = updates.State != UpdateState.Checking && updates.State != UpdateState.Downloading && updates.State != UpdateState.Development;
            Show("CheckButton", !Link.OverRelay && !ready);
        }
    }

    sealed class UpdateSettings : Page
    {
        const string Layout = @"
<Border Style='{DynamicResource SettingRow}' BorderThickness='0'>
  <StackPanel>
    <ToggleButton x:Name='AutomaticSwitch' Style='{DynamicResource Switch}' Margin='0' Content='Check for updates automatically'/>
    <TextBlock x:Name='UpdateAvailability' Style='{DynamicResource Muted}' Margin='0,4,0,0'/>
  </StackPanel>
</Border>";

        public UpdateSettings(PhoneLink link) : base(link, new Feature[0], Layout)
        {
            Toggle("AutomaticSwitch", link.Settings.CheckForUpdates, on =>
            {
                link.Settings.CheckForUpdates = on;
                link.Settings.Save();
            });
            Text("UpdateAvailability", LinkText.NeedsLocal);
        }

        public override void Render()
        {
            Find<System.Windows.Controls.Primitives.ToggleButton>("AutomaticSwitch").IsEnabled = !Link.OverRelay;
            Show("UpdateAvailability", Link.OverRelay);
        }
    }
}
