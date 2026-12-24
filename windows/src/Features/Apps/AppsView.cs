using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Duet
{
    sealed class AppsView : Page
    {
        static readonly string Layout = ViewFrame.Xaml("Apps", @"
<Border x:Name='Blocker' Style='{DynamicResource Panel}' MaxWidth='560' HorizontalAlignment='Left'>
  <StackPanel>
    <TextBlock x:Name='BlockerText' Style='{DynamicResource Body}' TextWrapping='Wrap'/>
    <Button x:Name='BlockerButton' Style='{DynamicResource AccentButton}' HorizontalAlignment='Left' Margin='0,12,0,0'/>
  </StackPanel>
</Border>
<StackPanel x:Name='Gallery'>
  <Border Width='360' HorizontalAlignment='Left' Margin='0,0,0,12'>
    <TextBox x:Name='Query' Style='{DynamicResource Field}' Tag='Search apps' AutomationProperties.Name='Search apps'/>
  </Border>
  <ContentControl x:Name='Nothing' Style='{DynamicResource Empty}' Content='Nothing matches' Tag='Try part of an app&#39;s name.' Visibility='Collapsed'/>
  <ListBox x:Name='Apps' AutomationProperties.Name='Apps' Background='Transparent' BorderThickness='0'>
    <ListBox.Template><ControlTemplate TargetType='ListBox'><ItemsPresenter/></ControlTemplate></ListBox.Template>
    <ListBox.ItemsPanel><ItemsPanelTemplate><WrapPanel IsItemsHost='True'/></ItemsPanelTemplate></ListBox.ItemsPanel>
    <ListBox.ContextMenu>
      <ContextMenu><MenuItem Header='Open'/><MenuItem InputGestureText='Ctrl+P'/></ContextMenu>
    </ListBox.ContextMenu>
    <ListBox.ItemTemplate>
      <DataTemplate>
        <Grid Width='92'>
          <StackPanel>
            <Grid Width='48' Height='48' Margin='0,6,0,0'>
              <Path x:Name='placeholder' Style='{DynamicResource Icon}' Data='{DynamicResource Icon.Apps}' Stroke='{DynamicResource TextFaint}' HorizontalAlignment='Center' VerticalAlignment='Center' Visibility='Collapsed'/>
              <Image Source='{Binding Icon}'/>
            </Grid>
            <TextBlock Style='{DynamicResource Body}' Text='{Binding Label}' TextAlignment='Center' TextWrapping='Wrap' TextTrimming='CharacterEllipsis' Height='40' Margin='0,8,0,0'/>
          </StackPanel>
          <Path x:Name='pin' Style='{DynamicResource Icon}' Data='{DynamicResource Icon.Pin}' Stroke='{DynamicResource Accent}' HorizontalAlignment='Right' VerticalAlignment='Top' Margin='0,0,10,0' Visibility='Collapsed'/>
        </Grid>
        <DataTemplate.Triggers>
          <DataTrigger Binding='{Binding Pinned}' Value='True'><Setter TargetName='pin' Property='Visibility' Value='Visible'/></DataTrigger>
          <DataTrigger Binding='{Binding Icon}' Value='{x:Null}'><Setter TargetName='placeholder' Property='Visibility' Value='Visible'/></DataTrigger>
        </DataTemplate.Triggers>
      </DataTemplate>
    </ListBox.ItemTemplate>
  </ListBox>
</StackPanel>", wide: true);

        readonly AppsFeature apps;
        int built = -1;

        public AppsView(PhoneLink link, AppsFeature apps) : base(link, new Feature[] { apps }, Layout)
        {
            this.apps = apps;
            var list = List;
            list.ItemContainerStyle = Look("Row");
            list.PreviewMouseLeftButtonUp += (s, e) =>
            {
                if (ItemsControl.ContainerFromElement(list, (DependencyObject)e.OriginalSource) is ListBoxItem item) apps.Open((PhoneApp)item.Content);
            };
            var items = list.ContextMenu.Items.Cast<MenuItem>().ToArray();
            list.ContextMenuOpening += (s, e) =>
            {
                if (ItemsControl.ContainerFromElement(list, (DependencyObject)e.OriginalSource) is ListBoxItem item) item.IsSelected = true;
                e.Handled = !(list.SelectedItem is PhoneApp);
            };
            list.ContextMenu.Opened += (s, e) => items[1].Header = (list.SelectedItem as PhoneApp)?.Pinned == true ? "Unpin" : "Pin";
            items[0].Click += (s, e) => Press(Key.Enter, ModifierKeys.None);
            items[1].Click += (s, e) => Press(Key.P, ModifierKeys.Control);
            Query.TextChanged += (s, e) =>
            {
                built = -1;
                Render();
            };
            PreviewKeyDown += (s, e) => e.Handled = Press(e.Key, Keyboard.Modifiers);
            On("BlockerButton", () =>
            {
                if (apps.Need == AppsNeed.SameWiFi) (Window.GetWindow(this) as MainWindow)?.ShowSettings();
                else apps.OpenPhonePage();
            });
        }

        ListBox List => Find<ListBox>("Apps");

        TextBox Query => Find<TextBox>("Query");

        protected override void Shown() => Dispatcher.BeginInvoke(new Action(() => Query.Focus()));

        public bool Press(Key key, ModifierKeys modifiers)
        {
            if (key == Key.F && modifiers == ModifierKeys.Control) return Query.Focus();
            if (Find<UIElement>("Gallery").Visibility != Visibility.Visible) return false;
            if (key == Key.Down && Query.IsKeyboardFocused && List.SelectedIndex >= 0)
                return (List.ItemContainerGenerator.ContainerFromIndex(List.SelectedIndex) as ListBoxItem)?.Focus() == true;
            if (!(List.SelectedItem is PhoneApp app)) return false;
            if (key == Key.Enter && modifiers == ModifierKeys.None) apps.Open(app);
            else if (key == Key.P && modifiers == ModifierKeys.Control) apps.TogglePin(app);
            else return false;
            return true;
        }

        public override void Render()
        {
            var need = apps.Need;
            var empty = !Link.IsConnected || (need == AppsNeed.Nothing && apps.Count == 0);
            if (!empty) ShowEmpty(null);
            else if (!Link.IsConnected) ShowEmpty(LinkText.State(Link), "Apps on your phone appear here.", "Apps");
            else ShowEmpty(apps.Loading ? "Loading apps…" : "No apps", "Apps on your phone appear here.", "Apps");
            Show("Blocker", need != AppsNeed.Nothing);
            Show("Gallery", need == AppsNeed.Nothing);
            Text("BlockerText", apps.NeedText ?? "");
            Find<Button>("BlockerButton").Content = need == AppsNeed.SameWiFi ? "Connection settings" : need == AppsNeed.Extras ? "Set up extras" : "Phone details";
            if (built != apps.Revision)
            {
                built = apps.Revision;
                var chosen = (List.SelectedItem as PhoneApp)?.Package;
                var shown = apps.Matching(Query.Text).ToList();
                List.ItemsSource = shown;
                List.SelectedItem = Query.Text.Trim().Length > 0 ? shown.FirstOrDefault() : shown.FirstOrDefault(app => app.Package == chosen);
                Find<UIElement>("Nothing").Visibility = shown.Count == 0 && apps.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            }
            if (need == AppsNeed.Nothing) apps.LoadIcons();
        }
    }
}
