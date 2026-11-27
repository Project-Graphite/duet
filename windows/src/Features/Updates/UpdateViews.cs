using System.Windows.Controls;

namespace Duet
{
    sealed class UpdateAbout : Page
    {
        const string Layout = @"
<Border Style='{StaticResource Card}'>
  <StackPanel>
    <TextBlock x:Name='UpdateState' Style='{StaticResource CardTitle}'/>
    <Expander x:Name='NotesDisclosure' Style='{StaticResource Disclosure}' Header='Release notes' Margin='0,12,0,0'>
      <TextBlock x:Name='UpdateNotes' Style='{StaticResource Small}'/>
    </Expander>
    <WrapPanel Margin='0,16,0,0'>
      <Button x:Name='InstallButton' Style='{StaticResource Primary}' Margin='0,0,8,0' Content='Install and restart'/>
      <Button x:Name='CheckButton' Style='{StaticResource Secondary}' Content='Check now'/>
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
            var ready = updates.State == UpdateState.Ready;
            Text("UpdateState", updates.Summary);
            Text("UpdateNotes", ready ? updates.Notes : "");
            Show("NotesDisclosure", ready && !string.IsNullOrEmpty(updates.Notes));
            Show("InstallButton", ready);
            Find<Button>("CheckButton").IsEnabled = updates.State != UpdateState.Checking && updates.State != UpdateState.Downloading && updates.State != UpdateState.Development;
            Show("CheckButton", !ready);
        }
    }

    sealed class UpdateSettings : Page
    {
        const string Layout = @"
<Border Style='{StaticResource Card}'>
  <ToggleButton x:Name='AutomaticSwitch' Style='{StaticResource ToggleRow}' Margin='0' Content='Check for updates automatically'/>
</Border>";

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
        }
    }
}
