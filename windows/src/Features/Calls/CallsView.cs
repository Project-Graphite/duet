using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace Duet
{
    sealed class CallsView : Page
    {
        static string Digit(string label) => @"
<Button Style='{DynamicResource Chip}' Tag='" + label + @"' HorizontalAlignment='Center' AutomationProperties.Name='" + label + @"'><TextBlock Text='" + label + @"' Width='28' TextAlignment='Center' FontSize='16'/></Button>";

        static readonly string Layout = @"
<StackPanel>
  <StackPanel.Resources>
    <DataTemplate x:Key='CallRow'>
      <Grid>
        <Grid.ColumnDefinitions><ColumnDefinition Width='Auto'/><ColumnDefinition Width='*'/></Grid.ColumnDefinitions>
        <Path Style='{DynamicResource Icon}' Data='{DynamicResource Icon.Call}' Stroke='{DynamicResource Accent}' Margin='0,0,12,0' VerticalAlignment='Center'/>
        <StackPanel Grid.Column='1'>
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
      </Grid>
    </DataTemplate>
    <DataTemplate x:Key='ContactRow'>
      <DockPanel>
        <TextBlock DockPanel.Dock='Right' Text='{Binding Number}' Style='{DynamicResource Muted}' Margin='12,0,0,0' VerticalAlignment='Center'/>
        <TextBlock Text='{Binding Name}' Style='{DynamicResource BodyStrong}' TextTrimming='CharacterEllipsis' TextWrapping='NoWrap'/>
      </DockPanel>
    </DataTemplate>
  </StackPanel.Resources>
  <TextBlock Style='{DynamicResource PageTitle}' Text='Calls'/>
  <Border x:Name='CurrentCall' Style='{DynamicResource Panel}' Background='{DynamicResource AccentSoft}' Visibility='Collapsed'>
    <DockPanel>
      <StackPanel DockPanel.Dock='Right' Orientation='Horizontal' VerticalAlignment='Center' Margin='16,0,0,0'>
        <Button x:Name='AnswerButton' Style='{DynamicResource AccentButton}' duet:Design.Glyph='{DynamicResource Icon.Call}' Content='Answer'/>
        <Button x:Name='DeclineButton' Style='{DynamicResource DangerButton}' Margin='8,0,0,0' duet:Design.Glyph='{DynamicResource Icon.HangUp}' Content='Decline'/>
        <Button x:Name='EndButton' Style='{DynamicResource DangerButton}' duet:Design.Glyph='{DynamicResource Icon.HangUp}' Content='End'/>
      </StackPanel>
      <StackPanel VerticalAlignment='Center'>
        <TextBlock x:Name='CallTitle' Style='{DynamicResource Headline}' TextTrimming='CharacterEllipsis'/>
        <TextBlock x:Name='CallText' Style='{DynamicResource Muted}'/>
      </StackPanel>
    </DockPanel>
  </Border>
  <Border Style='{DynamicResource Panel}'>
    <StackPanel>
      <TextBlock Style='{DynamicResource Headline}' Text='Dial'/>
      <DockPanel Margin='0,12,0,0'>
        <Button x:Name='CallButton' DockPanel.Dock='Right' Style='{DynamicResource AccentButton}' Margin='8,0,0,0' duet:Design.Glyph='{DynamicResource Icon.Call}' Content='Call'/>
        <TextBox x:Name='NumberField' Style='{DynamicResource Field}' Tag='Number' MaxLength='40' AutomationProperties.Name='Number'/>
      </DockPanel>
      <TextBlock x:Name='DialError' Style='{DynamicResource Muted}' Foreground='{DynamicResource Danger}' Margin='0,8,0,0' TextWrapping='Wrap' Visibility='Collapsed'/>
      <UniformGrid x:Name='Keypad' Columns='3' MaxWidth='240' HorizontalAlignment='Left' Margin='0,14,0,0'>"
            + string.Concat("123456789+0".Select(key => Digit(key.ToString()))) + @"
      </UniformGrid>
    </StackPanel>
  </Border>
  <Border Style='{DynamicResource Panel}'>
    <StackPanel>
      <TextBlock Style='{DynamicResource Headline}' Text='Contacts'/>
      <TextBox x:Name='SearchField' Style='{DynamicResource Field}' Tag='Search contacts' Margin='0,12,0,0' AutomationProperties.Name='Search contacts'/>
      <ListBox x:Name='Results' Style='{DynamicResource List}' ItemTemplate='{StaticResource ContactRow}' MaxHeight='190' Margin='0,8,0,0' Visibility='Collapsed' AutomationProperties.Name='Contacts'/>
      <TextBlock x:Name='NoResults' Style='{DynamicResource Muted}' Margin='2,10,0,0' Text='No matches' Visibility='Collapsed'/>
    </StackPanel>
  </Border>
  <Border Style='{DynamicResource Panel}'>
    <StackPanel>
      <TextBlock Style='{DynamicResource Headline}' Text='Recent'/>
      <ContentControl x:Name='NoHistory' Style='{DynamicResource Empty}'/>
      <ListBox x:Name='HistoryList' Style='{DynamicResource List}' ItemTemplate='{StaticResource CallRow}' Height='320' Margin='0,8,0,0' AutomationProperties.Name='Recent calls'/>
    </StackPanel>
  </Border>
  <TextBlock Style='{DynamicResource Muted}' Text='The call&apos;s audio stays on the phone.'/>
</StackPanel>";

        readonly CallsFeature calls;
        readonly ObservableCollection<ContactNumber> results = new ObservableCollection<ContactNumber>();
        readonly DispatcherTimer debounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
        string searched = "";

        public CallsView(PhoneLink link, CallsFeature calls) : base(link, new Feature[] { calls }, Layout)
        {
            this.calls = calls;
            Find<ListBox>("HistoryList").ItemsSource = calls.History;
            Find<ListBox>("Results").ItemsSource = results;
            foreach (Button key in Find<Panel>("Keypad").Children) key.Click += (s, e) => Find<TextBox>("NumberField").Text += (string)key.Tag;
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
            Find<ListBox>("HistoryList").SelectionChanged += (s, e) =>
            {
                var list = Find<ListBox>("HistoryList");
                if (!(list.SelectedItem is CallEntry entry)) return;
                list.SelectedItem = null;
                calls.Dial(entry.Number);
            };
            Find<ListBox>("Results").SelectionChanged += (s, e) =>
            {
                var list = Find<ListBox>("Results");
                if (!(list.SelectedItem is ContactNumber contact)) return;
                list.SelectedItem = null;
                Find<TextBox>("NumberField").Text = contact.Number;
                Find<TextBox>("NumberField").Focus();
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
        }

        void Dial() => calls.Dial(Find<TextBox>("NumberField").Text);

        async void Search()
        {
            var query = Find<TextBox>("SearchField").Text.Trim();
            searched = query;
            var found = query.Length == 0 ? new System.Collections.Generic.List<ContactNumber>() : await calls.Search(query);
            if (searched != query) return;
            results.Clear();
            foreach (var contact in found) results.Add(contact);
            Show("Results", results.Count > 0);
            Show("NoResults", query.Length > 0 && results.Count == 0);
        }

        protected override void Shown() => _ = calls.LoadLog();

        protected override void Hidden() => debounce.Stop();

        public override void Render()
        {
            var connected = Link.IsConnected;
            var busy = calls.State != "idle";
            var ringing = calls.State == "ringing";
            Show("CurrentCall", busy || calls.Placing != null);
            Text("CallTitle", busy ? calls.Caller : calls.Placing ?? "");
            Text("CallText", ringing ? "Incoming call" : busy ? "On a call" : "Calling…");
            Show("AnswerButton", ringing);
            Show("DeclineButton", ringing);
            Show("EndButton", calls.State == "active");
            Find<Button>("CallButton").IsEnabled = connected && !busy;
            Text("DialError", calls.DialError ?? "");
            Show("DialError", calls.DialError != null);
            Show("NoHistory", calls.History.Count == 0);
            Find<ContentControl>("NoHistory").Content = !connected ? LinkText.State(Link) : "No recent calls";
            Show("HistoryList", calls.History.Count > 0);
        }
    }
}
