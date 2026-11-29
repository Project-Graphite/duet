using System.Linq;
using System.Windows.Controls;

namespace Duet
{
    sealed class CallsWidget : Page
    {
        const int Recents = 3;

        static readonly string Layout = @"
<StackPanel>
  <StackPanel x:Name='CallPanel' Visibility='Collapsed'>
    <TextBlock x:Name='CallTitle' Style='{DynamicResource Headline}' TextTrimming='CharacterEllipsis'/>
    <TextBlock x:Name='CallText' Style='{DynamicResource Muted}'/>
    <WrapPanel Margin='0,12,0,0'>
      <Button x:Name='AnswerChip' Style='{DynamicResource Chip}' duet:Design.Glyph='{DynamicResource Icon.Call}' Content='Answer'/>
      <Button x:Name='DeclineChip' Style='{DynamicResource Chip}' duet:Design.Glyph='{DynamicResource Icon.HangUp}' Content='Decline'/>
      <Button x:Name='EndChip' Style='{DynamicResource Chip}' duet:Design.Glyph='{DynamicResource Icon.HangUp}' Content='End'/>
    </WrapPanel>
  </StackPanel>
  <StackPanel x:Name='IdlePanel'>"
            + string.Concat(Enumerable.Range(0, Recents).Select(i => @"
    <Button x:Name='Recent" + i + @"' Style='{DynamicResource RowButton}' Margin='0,5' Visibility='Collapsed'>
      <DockPanel>
        <Path DockPanel.Dock='Right' Style='{DynamicResource Icon}' Data='{DynamicResource Icon.Call}' Margin='8,0,0,0' VerticalAlignment='Center'/>
        <StackPanel>
          <TextBlock x:Name='RecentName" + i + @"' Style='{DynamicResource BodyStrong}' TextTrimming='CharacterEllipsis' TextWrapping='NoWrap'/>
          <TextBlock x:Name='RecentDetail" + i + @"' Style='{DynamicResource Muted}' TextTrimming='CharacterEllipsis' TextWrapping='NoWrap'/>
        </StackPanel>
      </DockPanel>
    </Button>")) + @"
    <Button x:Name='DialChip' Style='{DynamicResource Chip}' Margin='0,8,0,0' HorizontalAlignment='Left' duet:Design.Glyph='{DynamicResource Icon.Dialpad}' Content='Dial'/>
  </StackPanel>
</StackPanel>";

        readonly CallsFeature calls;

        public CallsWidget(PhoneLink link, CallsFeature calls) : base(link, new Feature[] { calls }, Layout)
        {
            this.calls = calls;
            On("AnswerChip", calls.Answer);
            On("DeclineChip", calls.End);
            On("EndChip", calls.End);
            On("DialChip", calls.RequestOpen);
            for (var i = 0; i < Recents; i++)
            {
                var name = "Recent" + i;
                On(name, () => calls.Dial((string)Find<Button>(name).Tag));
            }
        }

        protected override void Shown() => _ = calls.LoadLog();

        public override void Render()
        {
            var busy = calls.State != "idle";
            Show("CallPanel", busy);
            Show("IdlePanel", !busy);
            Show("AnswerChip", calls.State == "ringing");
            Show("DeclineChip", calls.State == "ringing");
            Show("EndChip", calls.State == "active");
            Text("CallTitle", calls.Caller);
            Text("CallText", calls.State == "ringing" ? "Incoming call" : "On a call");
            var recent = calls.History.GroupBy(entry => entry.Number).Select(group => group.First()).Take(Recents).ToList();
            for (var i = 0; i < Recents; i++)
            {
                var row = Find<Button>("Recent" + i);
                Show("Recent" + i, i < recent.Count);
                if (i >= recent.Count) continue;
                Text("RecentName" + i, recent[i].Title);
                Text("RecentDetail" + i, recent[i].Detail);
                Find<TextBlock>("RecentDetail" + i).SetResourceReference(TextBlock.ForegroundProperty, recent[i].IsMissed ? "Danger" : "TextMuted");
                row.Tag = recent[i].Number;
                System.Windows.Automation.AutomationProperties.SetName(row, "Call " + recent[i].Title);
            }
        }
    }
}
