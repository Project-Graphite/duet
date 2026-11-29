using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Duet
{
    sealed class MessagesView : Page
    {
        public static string Skeletons(string name, int rows) => "<StackPanel x:Name='" + name + "' Visibility='Collapsed'>"
            + string.Concat(Enumerable.Range(0, rows).Select(i => "<StackPanel Margin='10,8,10,6'><Border Style='{DynamicResource Skeleton}' Width='" + (120 + i * 17 % 60) + "' HorizontalAlignment='Left'/><Border Style='{DynamicResource Skeleton}' Height='10' Width='" + (180 + i * 23 % 70) + "' HorizontalAlignment='Left'/></StackPanel>"))
            + "</StackPanel>";

        static readonly string Layout = ViewFrame.Xaml("Messages", @"
<Grid x:Name='Panes' Height='520'>
  <Grid.Resources>
    <BooleanToVisibilityConverter x:Key='BoolVisible'/>
    <DataTemplate x:Key='ThreadRow'>
      <Grid>
        <Grid.ColumnDefinitions><ColumnDefinition Width='*'/><ColumnDefinition Width='Auto'/></Grid.ColumnDefinitions>
        <StackPanel>
          <TextBlock Text='{Binding Title}' Style='{DynamicResource BodyStrong}' TextTrimming='CharacterEllipsis' TextWrapping='NoWrap'/>
          <TextBlock Text='{Binding Snippet}' Style='{DynamicResource Muted}' TextTrimming='CharacterEllipsis' TextWrapping='NoWrap'/>
        </StackPanel>
        <StackPanel Grid.Column='1' Margin='10,0,0,0'>
          <TextBlock Text='{Binding TimeText}' Style='{DynamicResource Caption}' HorizontalAlignment='Right'/>
          <Border Visibility='{Binding HasUnread, Converter={StaticResource BoolVisible}}' Background='{DynamicResource Accent}' CornerRadius='9' MinWidth='18' Padding='6,1' HorizontalAlignment='Right' Margin='0,4,0,0'>
            <TextBlock Text='{Binding Unread}' Foreground='{DynamicResource OnAccent}' FontSize='11' FontWeight='SemiBold' TextAlignment='Center'/>
          </Border>
        </StackPanel>
      </Grid>
    </DataTemplate>
    <DataTemplate x:Key='Bubble'>
      <StackPanel Margin='0,2'>
        <TextBlock Text='{Binding Separator}' Visibility='{Binding HasSeparator, Converter={StaticResource BoolVisible}}' Style='{DynamicResource Caption}' HorizontalAlignment='Center' Margin='0,12,0,8'/>
        <Border CornerRadius='16' Padding='12,8' MaxWidth='420'>
          <Border.Style>
            <Style TargetType='Border'>
              <Setter Property='Background' Value='{DynamicResource SurfaceRaised}'/>
              <Setter Property='HorizontalAlignment' Value='Left'/>
              <Style.Triggers>
                <DataTrigger Binding='{Binding Sent}' Value='True'>
                  <Setter Property='Background' Value='{DynamicResource Accent}'/>
                  <Setter Property='HorizontalAlignment' Value='Right'/>
                </DataTrigger>
              </Style.Triggers>
            </Style>
          </Border.Style>
          <StackPanel>
            <ItemsControl ItemsSource='{Binding Pictures}' Focusable='False'>
              <ItemsControl.ItemTemplate>
                <DataTemplate>
                  <Border Background='{DynamicResource SurfaceOverlay}' CornerRadius='10' MinWidth='160' MinHeight='120' Margin='0,0,0,4' HorizontalAlignment='Left'>
                      <Grid>
                        <Image Source='{Binding Picture}' MaxWidth='260' MaxHeight='260' Stretch='Uniform'/>
                        <TextBlock Text='{Binding Availability}' VerticalAlignment='Center' Margin='10'/>
                      </Grid>
                  </Border>
                </DataTemplate>
              </ItemsControl.ItemTemplate>
            </ItemsControl>
            <TextBlock Text='{Binding Body}' Visibility='{Binding HasBody, Converter={StaticResource BoolVisible}}' TextWrapping='Wrap' FontSize='14'>
              <TextBlock.Style>
                <Style TargetType='TextBlock'>
                  <Setter Property='Foreground' Value='{DynamicResource Text}'/>
                  <Style.Triggers>
                    <DataTrigger Binding='{Binding Sent}' Value='True'><Setter Property='Foreground' Value='{DynamicResource OnAccent}'/></DataTrigger>
                  </Style.Triggers>
                </Style>
              </TextBlock.Style>
            </TextBlock>
          </StackPanel>
        </Border>
        <TextBlock Text='{Binding StateText}' Visibility='{Binding HasStateText, Converter={StaticResource BoolVisible}}' HorizontalAlignment='Right' Margin='0,2,4,0'>
          <TextBlock.Style>
            <Style TargetType='TextBlock'>
              <Setter Property='FontSize' Value='12'/><Setter Property='Foreground' Value='{DynamicResource TextMuted}'/>
              <Style.Triggers><DataTrigger Binding='{Binding Failed}' Value='True'><Setter Property='Foreground' Value='{DynamicResource Danger}'/></DataTrigger></Style.Triggers>
            </Style>
          </TextBlock.Style>
        </TextBlock>
      </StackPanel>
    </DataTemplate>
    <Style x:Key='BubbleRow' TargetType='ListBoxItem'>
      <Setter Property='Focusable' Value='False'/><Setter Property='HorizontalContentAlignment' Value='Stretch'/>
      <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ListBoxItem'><ContentPresenter/></ControlTemplate></Setter.Value></Setter>
    </Style>
  </Grid.Resources>
  <Grid.ColumnDefinitions><ColumnDefinition x:Name='ListColumn' Width='320'/><ColumnDefinition x:Name='ThreadColumn' Width='*'/></Grid.ColumnDefinitions>
  <Border x:Name='ListPane' Style='{DynamicResource Panel}' Padding='8' Margin='0,0,12,0'>
    <Grid>
      <Grid.RowDefinitions><RowDefinition Height='Auto'/><RowDefinition Height='*'/></Grid.RowDefinitions>
      <DockPanel x:Name='NewPanel' Margin='4,4,4,8' Visibility='Collapsed'>
        <Button x:Name='StartButton' DockPanel.Dock='Right' Margin='8,0,0,0' Content='Start'/>
        <TextBox x:Name='NewNumber' Style='{DynamicResource Field}' Tag='Number' AutomationProperties.Name='Number to message'/>
      </DockPanel>
      <ListBox x:Name='Conversations' Grid.Row='1' Style='{DynamicResource List}' ItemTemplate='{StaticResource ThreadRow}' AutomationProperties.Name='Conversations'/>"
            + "<Grid Grid.Row='1'>" + Skeletons("ConversationSkeleton", 6) + @"</Grid>

      <ContentControl x:Name='NoConversations' Grid.Row='1' Style='{DynamicResource Empty}' VerticalAlignment='Top'/>
    </Grid>
  </Border>
  <Border x:Name='ThreadPane' Grid.Column='1' Style='{DynamicResource Panel}' Padding='12' Margin='0'>
    <Grid>
      <ContentControl x:Name='NoThread' Style='{DynamicResource Empty}' Content='Pick a conversation' Tag='Or start a new message with a number. Only SMS and MMS pictures can be sent from here.'/>
      <Grid x:Name='ThreadBody'>
        <Grid.RowDefinitions><RowDefinition Height='Auto'/><RowDefinition Height='Auto'/><RowDefinition Height='*'/><RowDefinition Height='Auto'/></Grid.RowDefinitions>
        <DockPanel Margin='0,0,0,8'>
          <Button x:Name='BackButton' DockPanel.Dock='Left' Style='{DynamicResource IconButton}' duet:Design.Glyph='{DynamicResource Icon.Back}' AutomationProperties.Name='Back to conversations'/>
          <StackPanel VerticalAlignment='Center'>
            <TextBlock x:Name='ThreadTitle' Style='{DynamicResource Headline}' TextTrimming='CharacterEllipsis'/>
            <TextBlock x:Name='ThreadAddress' Style='{DynamicResource Caption}'/>
          </StackPanel>
        </DockPanel>
        <Button x:Name='OlderButton' Grid.Row='1' Style='{DynamicResource Chip}' HorizontalAlignment='Center' Margin='0,0,0,4' duet:Design.Glyph='{DynamicResource Icon.ArrowUp}' Content='Load earlier messages'/>
        <ListBox x:Name='Thread' Grid.Row='2' Style='{DynamicResource List}' ItemTemplate='{StaticResource Bubble}' ItemContainerStyle='{StaticResource BubbleRow}' AutomationProperties.Name='Messages'/>
        <DockPanel Grid.Row='3' Margin='0,8,0,0'>
          <Button x:Name='SendButton' DockPanel.Dock='Right' Style='{DynamicResource IconButton}' VerticalAlignment='Bottom' Margin='8,0,0,0' duet:Design.Glyph='{DynamicResource Icon.Send}' AutomationProperties.Name='Send'/>
          <TextBox x:Name='Composer' Style='{DynamicResource Field}' Tag='Message' MaxLength='2000' AcceptsReturn='True' TextWrapping='Wrap' MaxHeight='110' VerticalScrollBarVisibility='Auto' AutomationProperties.Name='Message'/>
        </DockPanel>
      </Grid>
    </Grid>
  </Border>
</Grid>", "NewButton");

        const double NarrowWidth = 640;

        readonly MessagesFeature messages;
        bool syncing;
        bool narrow;
        SmsMessage lastShown;
        ScrollViewer scroller;

        public MessagesView(PhoneLink link, MessagesFeature messages) : base(link, new Feature[] { messages }, Layout)
        {
            this.messages = messages;
            Find<ListBox>("Conversations").ItemsSource = messages.Threads;
            Find<ListBox>("Thread").ItemsSource = messages.Messages;
            Find<Button>("NewButton").Content = "New message";
            Find<Button>("NewButton").ToolTip = Design.Tip("New message", "Ctrl+N");
            Design.SetGlyph(Find<Button>("NewButton"), (Geometry)Design.Shared["Icon.Plus"]);
            Find<Button>("BackButton").ToolTip = Design.Tip("Back to conversations", "Alt+Left");
            Find<Button>("SendButton").ToolTip = Design.Tip("Send", "Enter");
            Find<ListBox>("Conversations").SelectionChanged += (s, e) =>
            {
                if (!syncing && Find<ListBox>("Conversations").SelectedItem is SmsThread thread) messages.OpenThread(thread);
            };
            On("BackButton", messages.CloseThread);
            On("NewButton", OpenNew);
            On("StartButton", StartNew);
            Find<TextBox>("NewNumber").KeyDown += (s, e) =>
            {
                if (e.Key == Key.Enter) StartNew();
                else if (e.Key == Key.Escape) Show("NewPanel", false);
            };
            On("SendButton", SendComposed);
            Find<TextBox>("Composer").PreviewKeyDown += (s, e) =>
            {
                if (e.Key != Key.Enter || Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)) return;
                e.Handled = true;
                SendComposed();
            };
            On("OlderButton", LoadOlder);
            PreviewKeyDown += Keys;
            SizeChanged += (s, e) => Refresh();
            Loaded += (s, e) =>
            {
                scroller = Ancestors().OfType<ScrollViewer>().FirstOrDefault();
                if (scroller == null) return;
                scroller.SizeChanged += Fit;
                Fit(null, null);
            };
            Unloaded += (s, e) =>
            {
                if (scroller != null) scroller.SizeChanged -= Fit;
                scroller = null;
            };
        }

        System.Collections.Generic.IEnumerable<DependencyObject> Ancestors()
        {
            for (var parent = VisualTreeHelper.GetParent(this); parent != null; parent = VisualTreeHelper.GetParent(parent)) yield return parent;
        }

        void Fit(object sender, SizeChangedEventArgs e) => Find<FrameworkElement>("Panes").Height = Math.Max(360, scroller.ViewportHeight - 64);

        void Keys(object sender, KeyEventArgs e)
        {
            var key = e.Key == Key.System ? e.SystemKey : e.Key;
            if (key == Key.N && Keyboard.Modifiers == ModifierKeys.Control && Link.IsConnected) OpenNew();
            else if (narrow && messages.OpenAddress != null && (key == Key.Escape || key == Key.Left && Keyboard.Modifiers == ModifierKeys.Alt)) messages.CloseThread();
            else return;
            e.Handled = true;
        }

        void OpenNew()
        {
            if (narrow && messages.OpenAddress != null) messages.CloseThread();
            Show("NewPanel", true);
            Find<TextBox>("NewNumber").Focus();
        }

        void StartNew()
        {
            var number = Find<TextBox>("NewNumber").Text.Trim();
            if (number.Length == 0) return;
            Find<TextBox>("NewNumber").Clear();
            Show("NewPanel", false);
            messages.OpenNumber(number);
            Find<TextBox>("Composer").Focus();
        }

        void SendComposed()
        {
            var composer = Find<TextBox>("Composer");
            var text = composer.Text;
            if (string.IsNullOrWhiteSpace(text) || messages.OpenAddress == null) return;
            composer.Clear();
            _ = messages.Send(messages.OpenAddress, text);
        }

        async void LoadOlder()
        {
            var first = messages.Messages.FirstOrDefault();
            await messages.LoadOlder();
            if (first != null) Find<ListBox>("Thread").ScrollIntoView(first);
        }

        protected override void Shown() => _ = messages.LoadThreads();

        public override void Render()
        {
            var connected = Link.IsConnected;
            foreach (var part in messages.Messages.SelectMany(message => message.Pictures)) part.ApplyRoute(Link.OverRelay);
            var open = messages.OpenAddress != null;
            narrow = ActualWidth > 0 && ActualWidth < NarrowWidth;
            var listShown = !narrow || !open;
            var threadShown = !narrow || open;
            Find<ColumnDefinition>("ListColumn").Width = narrow ? (listShown ? new GridLength(1, GridUnitType.Star) : new GridLength(0)) : new GridLength(320);
            Find<ColumnDefinition>("ThreadColumn").Width = threadShown ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
            Show("ListPane", listShown);
            Show("ThreadPane", threadShown);
            Find<FrameworkElement>("ListPane").Margin = new Thickness(0, 0, narrow ? 0 : 12, 0);
            Show("BackButton", narrow);
            Show("NoThread", !open);
            Show("ThreadBody", open);
            Show("OlderButton", open && messages.HasOlder);
            Text("ThreadTitle", messages.OpenName ?? messages.OpenAddress ?? "");
            Text("ThreadAddress", messages.OpenName == null ? "" : messages.OpenAddress ?? "");
            Show("ThreadAddress", messages.OpenName != null);
            Find<TextBox>("Composer").IsEnabled = connected;
            Find<Button>("SendButton").IsEnabled = connected;
            Find<Button>("NewButton").IsEnabled = connected;

            var empty = messages.Threads.Count == 0;
            var loading = empty && connected && messages.LoadingThreads;
            if (empty && !connected && !open) ShowEmpty(LinkText.State(Link), "Your text conversations appear here once your phone is connected.", "Message");
            else ShowEmpty(null);
            Show("ConversationSkeleton", loading);
            Show("NoConversations", empty && connected && !loading);
            Find<ContentControl>("NoConversations").Content = "No conversations";
            var conversations = Find<ListBox>("Conversations");
            var current = messages.Threads.FirstOrDefault(thread => thread.ThreadId != null && thread.ThreadId == messages.OpenThreadId);
            if (conversations.SelectedItem != current)
            {
                syncing = true;
                conversations.SelectedItem = current;
                syncing = false;
            }

            var last = messages.Messages.LastOrDefault();
            if (last == lastShown) return;
            lastShown = last;
            if (last != null) Dispatcher.BeginInvoke(new Action(() => Find<ListBox>("Thread").ScrollIntoView(last)), DispatcherPriority.Loaded);
        }
    }
}
