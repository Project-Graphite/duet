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
  <WrapPanel x:Name='IdlePanel'>"
            + string.Concat(Enumerable.Range(0, Recents).Select(i => "<Button x:Name='Recent" + i + "' Style='{DynamicResource Chip}' duet:Design.Glyph='{DynamicResource Icon.Call}' Visibility='Collapsed'/>")) + @"
    <Button x:Name='DialChip' Style='{DynamicResource Chip}' duet:Design.Glyph='{DynamicResource Icon.Dialpad}' Content='Dial'/>
  </WrapPanel>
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

        static string Short(string text) => text.Length > 14 ? text.Substring(0, 13) + "…" : text;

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
                var chip = Find<Button>("Recent" + i);
                Show("Recent" + i, i < recent.Count);
                if (i >= recent.Count) continue;
                chip.Content = Short(recent[i].Title);
                chip.Tag = recent[i].Number;
                chip.ToolTip = recent[i].Detail;
                System.Windows.Automation.AutomationProperties.SetName(chip, "Call " + recent[i].Title);
            }
        }
    }
}
