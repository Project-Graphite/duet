using System.Windows.Controls;

namespace Duet
{
    sealed class UpdateAbout : Page
    {
        const string Layout = @"
<Border Style='{DynamicResource Panel}'>
  <StackPanel>
    <DockPanel>
      <WrapPanel DockPanel.Dock='Right' VerticalAlignment='Center' Margin='16,0,0,0'>
        <Button x:Name='InstallButton' Style='{DynamicResource AccentButton}' Content='Install and restart'/>
        <Button x:Name='CheckButton' Style='{DynamicResource Button}' Content='Check now'/>
      </WrapPanel>
      <StackPanel VerticalAlignment='Center'>
        <TextBlock Style='{DynamicResource BodyStrong}' Text='Updates'/>
        <TextBlock x:Name='UpdateState' Style='{DynamicResource Muted}' Margin='0,2,0,0'/>
      </StackPanel>
    </DockPanel>
    <TextBlock x:Name='UpdateResult' Style='{DynamicResource Muted}' Margin='0,8,0,0'/>
    <Expander x:Name='NotesDisclosure' Style='{DynamicResource Disclosure}' Header='Release notes' Margin='0,12,0,0'>
      <TextBlock x:Name='UpdateNotes' Style='{DynamicResource Muted}'/>
    </Expander>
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
        static readonly string Layout = ViewFrame.SwitchRow("AutomaticSwitch", "Check for updates automatically", null, true);

        public UpdateSettings(PhoneLink link) : base(link, new Feature[0], Layout)
        {
            Toggle("AutomaticSwitch", link.Settings.CheckForUpdates, on =>
            {
                link.Settings.CheckForUpdates = on;
                link.Settings.Save();
            });
        }

        public override void Render()
        {
            var automatic = Find<System.Windows.Controls.Primitives.ToggleButton>("AutomaticSwitch");
            automatic.IsEnabled = !Link.OverRelay;
            automatic.Tag = Link.OverRelay ? LinkText.NeedsLocal : null;
        }
    }
}
