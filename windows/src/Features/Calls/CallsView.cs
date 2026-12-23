using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Duet
{
    sealed class CallsView : Page
    {
        static string Digit(string label) => @"
<Button Style='{DynamicResource Button}' Tag='" + label + @"' HorizontalAlignment='Stretch' Height='44' Margin='4' AutomationProperties.Name='" + label + @"'><TextBlock Text='" + label + @"' TextAlignment='Center' FontSize='18'/></Button>";

        static readonly string Layout = ViewFrame.Xaml("Calls", @"
  <StackPanel.Resources>
    <DataTemplate x:Key='CallRow'>
      <DockPanel>
        <Button DockPanel.Dock='Right' Style='{DynamicResource IconButton}' duet:Design.Glyph='{DynamicResource Icon.Call}' Margin='12,0,0,0' VerticalAlignment='Center' ToolTip='{Binding CallLabel}' AutomationProperties.Name='{Binding CallLabel}'/>
        <StackPanel VerticalAlignment='Center'>
          <TextBlock Text='{Binding Title}' Style='{DynamicResource BodyStrong}' TextTrimming='CharacterEllipsis' TextWrapping='NoWrap'/>
          <TextBlock Text='{Binding Detail}' FontSize='13' TextTrimming='CharacterEllipsis' TextWrapping='NoWrap'>
            <TextBlock.Style>
              <Style TargetType='TextBlock'>
                <Setter Property='Foreground' Value='{DynamicResource TextMuted}'/>
                <Style.Triggers><DataTrigger Binding='{Binding IsMissed}' Value='True'><Setter Property='Foreground' Value='{DynamicResource Danger}'/></DataTrigger></Style.Triggers>
              </Style>
            </TextBlock.Style>
          </TextBlock>
        </StackPanel>
      </DockPanel>
    </DataTemplate>
    <DataTemplate x:Key='ContactRow'>
      <DockPanel>
        <TextBlock DockPanel.Dock='Right' Text='{Binding Number}' Style='{DynamicResource Muted}' Margin='12,0,0,0' VerticalAlignment='Center'/>
        <TextBlock Text='{Binding Name}' Style='{DynamicResource BodyStrong}' TextTrimming='CharacterEllipsis' TextWrapping='NoWrap'/>
      </DockPanel>
    </DataTemplate>
  </StackPanel.Resources>
  <Border x:Name='CurrentCall' Style='{DynamicResource Panel}' Background='{DynamicResource SurfaceRaised}' Visibility='Collapsed'>
    <DockPanel>
      <StackPanel DockPanel.Dock='Right' Orientation='Horizontal' VerticalAlignment='Center' Margin='16,0,0,0'>
        <Button x:Name='AnswerButton' Style='{DynamicResource AccentButton}' duet:Design.Glyph='{DynamicResource Icon.Call}' Content='Answer'/>
        <Button x:Name='DeclineButton' Style='{DynamicResource DangerOutline}' Margin='8,0,0,0' duet:Design.Glyph='{DynamicResource Icon.HangUp}' Content='Decline'/>
        <Button x:Name='EndButton' Style='{DynamicResource DangerOutline}' duet:Design.Glyph='{DynamicResource Icon.HangUp}' Content='End'/>
      </StackPanel>
      <StackPanel VerticalAlignment='Center'>
        <TextBlock x:Name='CallTitle' Style='{DynamicResource Headline}' TextTrimming='CharacterEllipsis'/>
        <TextBlock x:Name='CallText' Style='{DynamicResource Muted}'/>
      </StackPanel>
    </DockPanel>
  </Border>
  <TextBlock x:Name='DialError' Style='{DynamicResource Muted}' Foreground='{DynamicResource Danger}' Margin='0,0,0,12' TextWrapping='Wrap' Visibility='Collapsed'/>
  <Grid x:Name='Panes' Height='520' MinHeight='370'>
    <Grid.ColumnDefinitions><ColumnDefinition x:Name='DialColumn' Width='300'/><ColumnDefinition x:Name='RecentColumn' Width='*'/></Grid.ColumnDefinitions>
    <Border x:Name='DialPane' Style='{DynamicResource Panel}' Margin='0,0,12,0' VerticalAlignment='Top'>
      <StackPanel>
        <DockPanel x:Name='DialHeader' Margin='0,0,0,12' Visibility='Collapsed'>
          <Button x:Name='BackButton' DockPanel.Dock='Left' Style='{DynamicResource IconButton}' duet:Design.Glyph='{DynamicResource Icon.Back}' AutomationProperties.Name='Back to recent calls'/>
          <TextBlock Style='{DynamicResource Headline}' Text='Dial' VerticalAlignment='Center' Margin='4,0,0,0'/>
        </DockPanel>
        <TextBox x:Name='NumberField' Style='{DynamicResource Field}' Tag='Number' MaxLength='40' AutomationProperties.Name='Number'/>
        <UniformGrid x:Name='Keypad' Columns='3' Width='240' HorizontalAlignment='Center' Margin='0,8,0,8'>"
            + string.Concat("123456789+0".Select(key => Digit(key.ToString()))) + @"
          <RepeatButton x:Name='BackspaceKey' Style='{DynamicResource IconButton}' Width='NaN' Height='44' Margin='4' HorizontalAlignment='Stretch' duet:Design.Glyph='M20 5H9l-6 7 6 7h11a1 1 0 0 0 1-1V6a1 1 0 0 0-1-1z M17 9.5l-5 5 M12 9.5l5 5' ToolTip='Delete' AutomationProperties.Name='Delete'/>
        </UniformGrid>
        <Button x:Name='CallButton' Style='{DynamicResource AccentButton}' HorizontalAlignment='Stretch' duet:Design.Glyph='{DynamicResource Icon.Call}' Content='Call'/>
        <TextBlock Style='{DynamicResource Caption}' Foreground='{DynamicResource TextMuted}' Margin='0,12,0,0' TextWrapping='Wrap' Text='The call&apos;s audio stays on the phone.'/>
      </StackPanel>
    </Border>
    <Border x:Name='RecentPane' Grid.Column='1' Style='{DynamicResource Panel}'>
      <Grid MaxWidth='760'>
      <Grid.RowDefinitions><RowDefinition Height='Auto'/><RowDefinition/></Grid.RowDefinitions>
      <StackPanel>
        <TextBox x:Name='SearchField' Style='{DynamicResource Field}' Tag='Search contacts' AutomationProperties.Name='Search contacts'/>
        <TextBlock x:Name='ResultsHeading' Style='{DynamicResource Caption}' Foreground='{DynamicResource TextMuted}' Text='Contacts' Margin='2,12,0,0' Visibility='Collapsed'/>
        <ListBox x:Name='Results' Style='{DynamicResource List}' ItemTemplate='{StaticResource ContactRow}' MaxHeight='190' Margin='0,4,0,0' Visibility='Collapsed' AutomationProperties.Name='Contacts'/>
        <TextBlock x:Name='NoResults' Style='{DynamicResource Muted}' Margin='2,10,0,0' Text='No matches' Visibility='Collapsed'/>
        <TextBlock Style='{DynamicResource Caption}' Foreground='{DynamicResource TextMuted}' Text='Recent' Margin='2,16,0,6'/>
      </StackPanel>
      <Grid Grid.Row='1'>"
            + MessagesView.Skeletons("HistorySkeleton", 5) + @"
        <ContentControl x:Name='NoHistory' Style='{DynamicResource Empty}'/>
        <ListBox x:Name='HistoryList' Style='{DynamicResource List}' ItemTemplate='{StaticResource CallRow}' AutomationProperties.Name='Recent calls'/>
      </Grid>
      </Grid>
    </Border>
  </Grid>", "DialButton", wide: true);

        const double NarrowWidth = 640;

        readonly CallsFeature calls;
        readonly ObservableCollection<ContactNumber> results = new ObservableCollection<ContactNumber>();
        readonly DispatcherTimer debounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
        string searched = "";
        bool narrow;
        bool dialing;

        public CallsView(PhoneLink link, CallsFeature calls) : base(link, new Feature[] { calls }, Layout)
        {
            this.calls = calls;
            Fill(Find<FrameworkElement>("Panes"));
            Find<ListBox>("HistoryList").ItemsSource = calls.History;
            Find<ListBox>("Results").ItemsSource = results;
            Find<Button>("DialButton").Content = "Dial";
            Design.SetGlyph(Find<Button>("DialButton"), (Geometry)Design.Shared["Icon.Dialpad"]);
            Find<Button>("BackButton").ToolTip = Design.Tip("Back to recent calls", "Alt+Left");
            Find<TextBox>("SearchField").ToolTip = Design.Tip("Search contacts", "Ctrl+F");
            foreach (var key in Find<Panel>("Keypad").Children.OfType<Button>()) key.Click += (s, e) => Find<TextBox>("NumberField").Text += (string)key.Tag;
            On("BackspaceKey", () =>
            {
                var field = Find<TextBox>("NumberField");
                if (field.Text.Length > 0) field.Text = field.Text.Substring(0, field.Text.Length - 1);
            });
            On("DialButton", () => Dialing(true));
            On("BackButton", () => Dialing(false));
            On("CallButton", Dial);
            Find<TextBox>("NumberField").KeyDown += (s, e) =>
            {
                if (e.Key == Key.Enter) Dial();
            };
            Find<TextBox>("NumberField").TextChanged += (s, e) =>
            {
                var field = (TextBox)s;
                var allowed = Regex.Replace(field.Text, @"[^\d+ ().\-]", "");
                if (allowed == field.Text) return;
                var caret = field.CaretIndex - (field.Text.Length - allowed.Length);
                field.Text = allowed;
                field.CaretIndex = Math.Max(0, caret);
            };
            On("AnswerButton", calls.Answer);
            On("DeclineButton", calls.End);
            On("EndButton", calls.End);
            Find<ListBox>("HistoryList").AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler((s, e) =>
            {
                if ((e.OriginalSource as FrameworkElement)?.DataContext is CallEntry entry) calls.Dial(entry.Number);
            }));
            Find<ListBox>("HistoryList").KeyDown += (s, e) =>
            {
                if (e.Key == Key.Enter && e.OriginalSource is ListBoxItem row && row.DataContext is CallEntry entry) calls.Dial(entry.Number);
            };
            Find<ListBox>("Results").SelectionChanged += (s, e) =>
            {
                var list = Find<ListBox>("Results");
                if (!(list.SelectedItem is ContactNumber contact)) return;
                list.SelectedItem = null;
                Find<TextBox>("NumberField").Text = contact.Number;
                Dialing(true);
            };
            Find<TextBox>("SearchField").TextChanged += (s, e) =>
            {
                debounce.Stop();
                debounce.Start();
            };
            debounce.Tick += (s, e) =>
            {
                debounce.Stop();
                Search();
            };
            PreviewKeyDown += Keys;
            SizeChanged += (s, e) => Refresh();
        }

        void Keys(object sender, KeyEventArgs e)
        {
            var key = e.Key == Key.System ? e.SystemKey : e.Key;
            if (key == Key.F && Keyboard.Modifiers == ModifierKeys.Control)
            {
                Dialing(false);
                Find<TextBox>("SearchField").Focus();
            }
            else if (narrow && dialing && (key == Key.Escape || key == Key.Left && Keyboard.Modifiers == ModifierKeys.Alt)) Dialing(false);
            else return;
            e.Handled = true;
        }

        void Dialing(bool on)
        {
            dialing = on;
            Refresh();
            if (on) Find<TextBox>("NumberField").Focus();
        }

        void Dial() => calls.Dial(Find<TextBox>("NumberField").Text);

        async void Search()
        {
            var query = Find<TextBox>("SearchField").Text.Trim();
            searched = query;
            var found = query.Length == 0 ? new System.Collections.Generic.List<ContactNumber>() : await calls.FindContacts(query);
            if (searched != query) return;
            results.Clear();
            foreach (var contact in found) results.Add(contact);
            Show("Results", results.Count > 0);
            Show("ResultsHeading", results.Count > 0);
            Show("NoResults", query.Length > 0 && results.Count == 0);
        }

        protected override void Shown() => _ = calls.LoadLog();

        protected override void Hidden() => debounce.Stop();

        public override void Render()
        {
            var connected = Link.IsConnected;
            var busy = calls.State != "idle";
            var ringing = calls.State == "ringing";
            if (calls.TakePendingNumber() is string pending)
            {
                Find<TextBox>("NumberField").Text = pending;
                dialing = true;
            }
            narrow = ActualWidth > 0 && ActualWidth < NarrowWidth;
            var dialShown = !narrow || dialing;
            var recentShown = !narrow || !dialing;
            Find<ColumnDefinition>("DialColumn").Width = narrow ? (dialShown ? new GridLength(1, GridUnitType.Star) : new GridLength(0)) : new GridLength(300);
            Find<ColumnDefinition>("RecentColumn").Width = recentShown ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
            Show("DialPane", dialShown);
            Show("RecentPane", recentShown);
            Find<FrameworkElement>("DialPane").Margin = new Thickness(0, 0, narrow ? 0 : 12, 0);
            Show("DialHeader", narrow);
            Show("DialButton", narrow && !dialing);
            Show("CurrentCall", busy || calls.Placing != null);
            Text("CallTitle", busy ? calls.Caller : calls.Placing ?? "");
            Text("CallText", ringing ? "Incoming call" : busy ? "On a call" : "Calling…");
            Show("AnswerButton", ringing);
            Show("DeclineButton", ringing);
            Show("EndButton", calls.State == "active");
            Find<Button>("CallButton").IsEnabled = connected && !busy;
            Find<Button>("DialButton").IsEnabled = connected;
            Text("DialError", calls.DialError ?? "");
            Show("DialError", calls.DialError != null);
            var empty = calls.History.Count == 0;
            var loading = empty && connected && calls.LoadingLog;
            if (empty && !connected) ShowEmpty(LinkText.State(Link), "Your calls and the dial pad appear here once your phone is connected.", "Call");
            else ShowEmpty(null);
            Show("HistorySkeleton", loading);
            Show("NoHistory", empty && connected && !loading);
            Find<ContentControl>("NoHistory").Content = "No recent calls";
            Show("HistoryList", !empty);
        }
    }
}
