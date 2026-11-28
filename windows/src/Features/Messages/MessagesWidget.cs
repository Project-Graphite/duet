using System.Linq;
using System.Threading.Tasks;
using System.Windows.Controls;
using System.Windows.Input;

namespace Duet
{
    sealed class MessagesWidget : Page
    {
        const int Rows = 3;

        static string Row(int i) => @"
<Border x:Name='Row" + i + @"' Padding='0,5' Visibility='Collapsed'>
  <StackPanel>
    <Button x:Name='Open" + i + @"' Style='{StaticResource Tap}'>
      <Grid>
        <Grid.ColumnDefinitions><ColumnDefinition Width='*'/><ColumnDefinition Width='Auto'/></Grid.ColumnDefinitions>
        <StackPanel>
          <TextBlock x:Name='Name" + i + @"' Style='{DynamicResource BodyStrong}' TextTrimming='CharacterEllipsis' TextWrapping='NoWrap'/>
          <TextBlock x:Name='Snippet" + i + @"' Style='{DynamicResource Muted}' TextTrimming='CharacterEllipsis' TextWrapping='NoWrap'/>
        </StackPanel>
        <StackPanel Grid.Column='1' Margin='8,0,0,0'>
          <TextBlock x:Name='Time" + i + @"' Style='{DynamicResource Caption}' HorizontalAlignment='Right'/>
          <Border x:Name='Unread" + i + @"' Background='{DynamicResource Accent}' CornerRadius='9' MinWidth='18' Padding='6,1' HorizontalAlignment='Right' Margin='0,4,0,0' Visibility='Collapsed'>
            <TextBlock x:Name='UnreadText" + i + @"' Foreground='{DynamicResource OnAccent}' FontSize='11' FontWeight='SemiBold' TextAlignment='Center'/>
          </Border>
        </StackPanel>
      </Grid>
    </Button>
    <Grid x:Name='Reply" + i + @"' Margin='0,6,0,0'>
      <Grid.Style>
        <Style TargetType='Grid'>
          <Setter Property='Visibility' Value='Collapsed'/>
          <Style.Triggers>
            <DataTrigger Binding='{Binding IsMouseOver, ElementName=Row" + i + @"}' Value='True'><Setter Property='Visibility' Value='Visible'/></DataTrigger>
            <DataTrigger Binding='{Binding IsKeyboardFocusWithin, ElementName=Row" + i + @"}' Value='True'><Setter Property='Visibility' Value='Visible'/></DataTrigger>
          </Style.Triggers>
        </Style>
      </Grid.Style>
      <Grid.ColumnDefinitions><ColumnDefinition Width='*'/><ColumnDefinition Width='Auto'/></Grid.ColumnDefinitions>
      <TextBox x:Name='Box" + i + @"' Style='{DynamicResource Field}' Tag='Reply' MaxLength='2000' AutomationProperties.Name='Reply'/>
      <Button x:Name='Send" + i + @"' Grid.Column='1' Style='{DynamicResource IconButton}' Margin='4,0,0,0' duet:Design.Glyph='{DynamicResource Icon.Send}' AutomationProperties.Name='Send reply' ToolTip='Send reply'/>
    </Grid>
  </StackPanel>
</Border>";

        static readonly string Layout = @"
<StackPanel>
  <StackPanel.Resources>
    <Style x:Key='Tap' TargetType='Button'>
      <Setter Property='Cursor' Value='Hand'/><Setter Property='HorizontalContentAlignment' Value='Stretch'/><Setter Property='FocusVisualStyle' Value='{DynamicResource FocusRing}'/>
      <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'><Border Background='Transparent' CornerRadius='8'><ContentPresenter/></Border></ControlTemplate></Setter.Value></Setter>
    </Style>
  </StackPanel.Resources>
  <ContentControl x:Name='Nothing' Style='{DynamicResource Empty}'/>"
            + MessagesView.Skeletons("Loading", Rows)
            + string.Concat(Enumerable.Range(0, Rows).Select(Row)) + @"
  <TextBlock x:Name='Problem' Style='{DynamicResource Muted}' Foreground='{DynamicResource Danger}' Margin='0,6,0,0' TextWrapping='Wrap' Visibility='Collapsed'/>
</StackPanel>";

        readonly MessagesFeature messages;
        string replyError;

        public MessagesWidget(PhoneLink link, MessagesFeature messages) : base(link, new Feature[] { messages }, Layout)
        {
            this.messages = messages;
            for (var i = 0; i < Rows; i++)
            {
                var index = i;
                On("Open" + i, () =>
                {
                    if (index >= messages.Threads.Count) return;
                    messages.OpenThread(messages.Threads[index]);
                    messages.RequestOpen();
                });
                On("Send" + i, () => _ = Reply(index));
                Find<TextBox>("Box" + i).PreviewKeyDown += (s, e) =>
                {
                    if (e.Key != Key.Enter) return;
                    e.Handled = true;
                    _ = Reply(index);
                };
            }
        }

        async Task Reply(int index)
        {
            var box = Find<TextBox>("Box" + index);
            if (index >= messages.Threads.Count || string.IsNullOrWhiteSpace(box.Text)) return;
            var text = box.Text;
            box.Clear();
            await messages.Send(messages.Threads[index].Address, text);
            replyError = messages.SendError;
            Render();
        }

        protected override void Shown() => _ = messages.LoadThreads();

        public override void Render()
        {
            var shown = messages.Threads.Take(Rows).ToList();
            for (var i = 0; i < Rows; i++)
            {
                Show("Row" + i, i < shown.Count);
                if (i >= shown.Count) continue;
                Text("Name" + i, shown[i].Title);
                Text("Snippet" + i, shown[i].Snippet);
                Text("Time" + i, shown[i].TimeText);
                Text("UnreadText" + i, shown[i].Unread.ToString());
                Show("Unread" + i, shown[i].HasUnread);
            }
            var loading = shown.Count == 0 && Link.IsConnected && messages.LoadingThreads;
            Show("Loading", loading);
            Show("Nothing", shown.Count == 0 && !loading);
            Find<ContentControl>("Nothing").Content = !Link.IsConnected ? LinkText.State(Link) : "No conversations";
            Show("Problem", replyError != null);
            Text("Problem", "Not sent: " + replyError);
        }
    }
}
