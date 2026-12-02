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
        <Button x:Name='DownloadButton' Style='{DynamicResource AccentButton}' Content='Download and install'/>
        <Button x:Name='InstallButton' Style='{DynamicResource AccentButton}' Content='Install and restart'/>
        <Button x:Name='RetryButton' Style='{DynamicResource AccentButton}' Content='Try again'/>
        <Button x:Name='CancelButton' Style='{DynamicResource Button}' Content='Cancel'/>
        <Button x:Name='CheckButton' Style='{DynamicResource Button}' Content='Check now'/>
      </WrapPanel>
      <StackPanel VerticalAlignment='Center'>
        <TextBlock Style='{DynamicResource BodyStrong}' Text='Updates'/>
        <TextBlock x:Name='UpdateState' Style='{DynamicResource Muted}' Margin='0,2,0,0'/>
      </StackPanel>
    </DockPanel>
    <ProgressBar x:Name='DownloadBar' Style='{DynamicResource Progress}' Margin='0,12,0,0'/>
    <TextBlock x:Name='DownloadLine' Style='{DynamicResource Muted}' Margin='0,6,0,0'/>
    <TextBlock x:Name='UpdateResult' Style='{DynamicResource Muted}' Margin='0,8,0,0'/>
    <TextBlock x:Name='PhoneUpdateNote' Style='{DynamicResource Muted}' Margin='0,8,0,0' Text='Phone update: " + LinkText.NeedsLocal + @"'/>
    <Expander x:Name='NotesDisclosure' Style='{DynamicResource Disclosure}' Header='What&apos;s new' IsExpanded='True' Margin='0,12,0,0'>
      <TextBlock x:Name='UpdateNotes' Style='{DynamicResource Muted}'/>
    </Expander>
    <Expander x:Name='ChangelogDisclosure' Style='{DynamicResource Disclosure}' Header='Changelog' Margin='0,12,0,0'/>
  </StackPanel>
</Border>";

        readonly UpdateFeature updates;

        public UpdateAbout(PhoneLink link, UpdateFeature updates) : base(link, new Feature[] { updates }, Layout)
        {
            this.updates = updates;
            On("DownloadButton", updates.DownloadAndInstall);
            On("InstallButton", updates.Install);
            On("RetryButton", updates.TryAgain);
            On("CancelButton", updates.Cancel);
            On("CheckButton", updates.CheckNow);
            var changelog = Find<Expander>("ChangelogDisclosure");
            changelog.Expanded += (sender, args) =>
            {
                if (changelog.Content == null) changelog.Content = Changelog.History();
            };
        }

        public override void Render()
        {
            var ready = updates.State == UpdateState.Ready;
            var found = updates.State == UpdateState.Found;
            var downloading = updates.State == UpdateState.Downloading;
            var failed = updates.State == UpdateState.Failed;
            Text("UpdateState", updates.Summary);
            Show("DownloadBar", downloading);
            Show("DownloadLine", downloading);
            Find<ProgressBar>("DownloadBar").Value = updates.Total == 0 ? 0 : (double)updates.Received / updates.Total;
            Text("DownloadLine", updates.ProgressLine);
            Text("UpdateResult", updates.ResultLine ?? "");
            Show("UpdateResult", updates.ResultLine != null);
            Show("PhoneUpdateNote", Link.OverAway && updates.PhoneUpdatePending);
            Find<TextBlock>("UpdateResult").SetResourceReference(TextBlock.ForegroundProperty, updates.ResultFailed ? "Danger" : "TextMuted");
            var notes = ready || found || downloading;
            Text("UpdateNotes", notes ? updates.Notes : "");
            Show("NotesDisclosure", notes && !string.IsNullOrEmpty(updates.Notes));
            Show("DownloadButton", found);
            Show("InstallButton", ready);
            Show("RetryButton", failed);
            Show("CancelButton", updates.Cancellable);
            Find<Button>("CheckButton").IsEnabled = updates.State != UpdateState.Checking && updates.State != UpdateState.Downloading && updates.State != UpdateState.Development;
            Show("CheckButton", !ready && !found && !updates.Cancellable);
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
        }
    }
}
