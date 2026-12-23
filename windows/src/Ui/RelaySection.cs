using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Duet
{
    sealed class RelaySection : Page
    {
        const string Layout = @"
<StackPanel>
  <Border x:Name='JoinRow' Style='{DynamicResource SettingRow}' BorderThickness='0,1,0,0'>
    <StackPanel>
      <TextBlock Style='{DynamicResource SettingLabel}' Text='Join a relay'/>
      <TextBlock Style='{DynamicResource Muted}' Text='A relay connects your phone and PC from any network, without opening a port on your router. The person who runs it has to invite you.'/>
      <DockPanel Margin='0,12,0,0'>
        <Button x:Name='JoinButton' DockPanel.Dock='Right' Style='{DynamicResource AccentButton}' Content='Join' Margin='8,0,0,0'/>
        <TextBox x:Name='InviteLink' Style='{DynamicResource Field}' Tag='Paste your invite link' AutomationProperties.Name='Invite link'/>
      </DockPanel>
      <TextBlock x:Name='JoinNote' Style='{DynamicResource Muted}' Margin='0,8,0,0' Visibility='Collapsed'/>
      <Button x:Name='HostButton' Style='{DynamicResource Button}' HorizontalAlignment='Left' Margin='0,12,0,0' Content='Run your own relay'/>
    </StackPanel>
  </Border>
  <StackPanel x:Name='JoinedPanel'>
    <Border Style='{DynamicResource SettingRow}' BorderThickness='0,1,0,0'>
      <DockPanel>
        <Button x:Name='LeaveButton' DockPanel.Dock='Right' Style='{DynamicResource Button}' Margin='12,0,0,0' VerticalAlignment='Center' Content='Leave'/>
        <StackPanel VerticalAlignment='Center'>
          <TextBlock x:Name='RelayHost' Style='{DynamicResource SettingLabel}'/>
          <TextBlock x:Name='RelayStatus' Style='{DynamicResource Muted}'/>
          <TextBlock x:Name='LeaveNote' Style='{DynamicResource Muted}' Margin='0,8,0,0' Visibility='Collapsed'/>
        </StackPanel>
      </DockPanel>
    </Border>
    <StackPanel x:Name='OwnerPanel'>
      <StackPanel x:Name='People'/>
      <Border Style='{DynamicResource SettingRow}' BorderThickness='0,1,0,0'>
        <StackPanel>
          <TextBlock Style='{DynamicResource SettingLabel}' Text='Invite someone'/>
          <TextBlock Style='{DynamicResource Muted}' Text='They get their own access. They can use the relay, but not see you or your devices.'/>
          <DockPanel Margin='0,12,0,0'>
            <Button x:Name='InviteButton' DockPanel.Dock='Right' Style='{DynamicResource Button}' Content='Create link' Margin='8,0,0,0'/>
            <TextBox x:Name='GuestName' Style='{DynamicResource Field}' Tag='Their name' MaxLength='60' AutomationProperties.Name='Name of the person to invite'/>
          </DockPanel>
          <StackPanel x:Name='CreatedPanel' Visibility='Collapsed' Margin='0,8,0,0'>
            <DockPanel>
              <Button x:Name='CopyButton' DockPanel.Dock='Right' Style='{DynamicResource AccentButton}' Content='Copy link' Margin='8,0,0,0'/>
              <TextBox x:Name='CreatedLink' Style='{DynamicResource Field}' IsReadOnly='True' AutomationProperties.Name='Created invite link'/>
            </DockPanel>
            <TextBlock x:Name='CreatedNote' Style='{DynamicResource Muted}' Margin='0,8,0,0'/>
          </StackPanel>
          <TextBlock x:Name='OwnerNote' Style='{DynamicResource Muted}' Margin='0,8,0,0' Visibility='Collapsed'/>
        </StackPanel>
      </Border>
    </StackPanel>
  </StackPanel>
</StackPanel>";

        static readonly TimeSpan ConfirmFor = TimeSpan.FromSeconds(4);

        readonly Relay relay;
        bool listed;

        public RelaySection(PhoneLink link) : base(link, new Feature[0], Layout)
        {
            relay = link.Relay;
            var invite = Find<TextBox>("InviteLink");
            invite.TextChanged += (s, e) =>
            {
                var parsed = RelayInvite.Parse(invite.Text);
                Find<Button>("JoinButton").IsEnabled = parsed != null;
                Note("JoinNote", parsed != null ? "Joins " + parsed.Host + ". Whoever runs it can see when you use it and how much data you send, but not what you send."
                    : invite.Text.Trim().Length == 0 ? null : "That isn't a whole invite link. Copy it again.");
            };
            Find<Button>("JoinButton").IsEnabled = false;
            On("JoinButton", () => Join(RelayInvite.Parse(invite.Text)));
            On("HostButton", () => Process.Start(AppInfo.RelayGuideUrl));
            Confirmed(Find<Button>("LeaveButton"), "Leave for good?", () => Work("LeaveButton", null, link.LeaveRelay));
            On("InviteButton", () => Work("InviteButton", "OwnerNote", async () =>
            {
                var name = Find<TextBox>("GuestName").Text.Trim();
                Find<TextBox>("CreatedLink").Text = await relay.Invite(name);
                Text("CreatedNote", "Send this to " + (name.Length == 0 ? "one person" : name) + ". It works once, for one day.");
                Find<TextBox>("GuestName").Text = "";
                Show("CreatedPanel", true);
            }));
            On("CopyButton", () =>
            {
                try
                {
                    Clipboard.SetText(Find<TextBox>("CreatedLink").Text);
                    Text("CreatedNote", "Copied. It works once, for one day.");
                }
                catch (COMException)
                {
                    Text("CreatedNote", "Another app is using the clipboard. Try again.");
                }
            });
        }

        public void Offer(string link)
        {
            Find<TextBox>("InviteLink").Text = link;
            Note("LeaveNote", "To use the new invite, leave " + relay.Host + " first.");
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
            {
                var target = Find<FrameworkElement>(Member ? "LeaveButton" : "JoinButton");
                target.BringIntoView();
                target.Focus();
            }));
        }

        bool Member => relay.Joined && relay.State != RelayState.Removed;

        protected override void Shown() => listed = false;

        void Join(RelayInvite invite) => Work("JoinButton", "JoinNote", async () =>
        {
            Note("JoinNote", "Joining " + invite.Host + "…");
            await Link.JoinRelay(invite);
            Find<TextBox>("InviteLink").Text = "";
        });

        async void Work(string button, string note, Func<Task> work)
        {
            var pressed = Find<Button>(button);
            pressed.IsEnabled = false;
            try
            {
                await work();
            }
            catch (IOException error)
            {
                Log.Write("relay: " + Log.Describe(error));
                if (note != null) Note(note, Explain(error));
            }
            finally
            {
                pressed.IsEnabled = true;
            }
        }

        static string Explain(IOException error)
        {
            switch ((error as RelayRefused)?.Reason)
            {
                case null: return "Couldn't reach the relay. Check the internet connection and try again.";
                case "invalid-invite": return "This invite was used already or has expired. Ask for a new one.";
                case "already-joined": return "This PC already uses this relay.";
                case "bad-proof": return "The relay runs under a different name than this link. Tell the person who runs it.";
                case "too-many-tries": return "Too many tries. Wait a minute.";
                default: return error.Message + ".";
            }
        }

        void Note(string name, string text)
        {
            Text(name, text);
            Show(name, text != null);
        }

        static void Confirmed(Button button, string question, Action action)
        {
            var label = button.Content;
            var reset = new DispatcherTimer { Interval = ConfirmFor };
            Action restore = () =>
            {
                reset.Stop();
                button.Content = label;
            };
            reset.Tick += (s, e) => restore();
            button.Click += (s, e) =>
            {
                if (reset.IsEnabled)
                {
                    restore();
                    action();
                    return;
                }
                button.Content = question;
                Design.Settle(button);
                reset.Start();
            };
        }

        async void ListPeople()
        {
            listed = true;
            RelayPerson[] people;
            try
            {
                people = await relay.People();
            }
            catch (IOException error)
            {
                Log.Write("relay people: " + Log.Describe(error));
                return;
            }
            var host = Find<StackPanel>("People");
            host.Children.Clear();
            foreach (var person in people.Where(person => !person.Owner)) host.Children.Add(Row(person));
            Render();
        }

        Border Row(RelayPerson person)
        {
            var row = new DockPanel();
            var remove = new Button { Style = Look("Button"), Content = "Remove", Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            System.Windows.Automation.AutomationProperties.SetName(remove, "Remove " + person.Name);
            DockPanel.SetDock(remove, Dock.Right);
            Confirmed(remove, "Remove for good?", async () =>
            {
                try
                {
                    await relay.Remove(person);
                    Note("OwnerNote", null);
                }
                catch (IOException error)
                {
                    Note("OwnerNote", Explain(error));
                }
                ListPeople();
            });
            row.Children.Add(remove);
            var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            text.Children.Add(new TextBlock { Style = Look("SettingLabel"), Text = person.Name });
            text.Children.Add(new TextBlock { Style = Look("Muted"), Text = (person.Online ? "Online" : "Last online " + person.Seen.ToString("d MMM, HH:mm")) + ". " + FileTransfer.FormatSize(person.Used) + " this month." });
            row.Children.Add(text);
            return new Border { Style = Look("SettingRow"), BorderThickness = new Thickness(0, 1, 0, 0), Child = row };
        }

        public override void Render()
        {
            var joined = Member;
            var owner = joined && relay.Owner && relay.State == RelayState.Ready;
            Show("JoinRow", !joined);
            Show("JoinedPanel", joined);
            Show("OwnerPanel", owner);
            if (relay.State == RelayState.Removed && Find<TextBox>("InviteLink").Text.Length == 0) Note("JoinNote", "This PC no longer has access to " + relay.Host + ". Ask for a new invite.");
            Text("RelayHost", relay.Host);
            Text("RelayStatus", !Link.Settings.Away ? "Off while Away mode is off."
                : Link.Settings.ConnectOver != ConnectOver.Auto ? "Away mode needs Connect over set to Auto."
                : relay.State == RelayState.Unreachable ? "Can't reach the relay. Trying again."
                : relay.State == RelayState.Connecting ? "Connecting…"
                : "Ready. " + FileTransfer.FormatSize(relay.Used) + (relay.Limit > 0 ? " of " + FileTransfer.FormatSize(relay.Limit) : "") + " used this month.");
            if (owner && !listed) ListPeople();
            if (!owner) listed = false;
        }
    }
}
