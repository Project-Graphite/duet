using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace Duet
{
    sealed class FilesView : Page
    {
        enum Editing
        {
            None,
            Rename,
            NewFolder,
            Delete
        }

        static readonly string Layout = ViewFrame.Xaml("Files", @"
<Grid x:Name='PreviewSplit' Height='520'>
<Border x:Name='BrowserPanel' Style='{DynamicResource Panel}' AllowDrop='True'>
  <DockPanel>
    <DockPanel DockPanel.Dock='Top'>
      <Button x:Name='RefreshButton' DockPanel.Dock='Right' Style='{DynamicResource IconButton}' duet:Design.Glyph='{DynamicResource Icon.Refresh}' AutomationProperties.Name='Refresh'/>
      <Button x:Name='NewFolderChip' DockPanel.Dock='Right' Style='{DynamicResource IconButton}' duet:Design.Glyph='{DynamicResource Icon.Plus}' ToolTip='New folder' AutomationProperties.Name='New folder'/>
      <Button x:Name='UploadChip' DockPanel.Dock='Right' Style='{DynamicResource IconButton}' duet:Design.Glyph='{DynamicResource Icon.ArrowUp}' ToolTip='Upload here' AutomationProperties.Name='Upload here'/>
      <Button x:Name='UpButton' DockPanel.Dock='Left' Style='{DynamicResource IconButton}' duet:Design.Glyph='{DynamicResource Icon.Back}' AutomationProperties.Name='Up one folder'/>
      <WrapPanel x:Name='Crumbs' VerticalAlignment='Center' Margin='4,0,0,0'/>
    </DockPanel>
    <TextBlock x:Name='BrowserNotice' DockPanel.Dock='Bottom' Style='{DynamicResource Muted}' Margin='0,8,0,0' TextWrapping='Wrap'/>
    <StackPanel x:Name='ActionBar' DockPanel.Dock='Top'>
      <StackPanel x:Name='ItemActions' Orientation='Horizontal' Margin='0,12,0,0' Visibility='Collapsed'>
        <Button x:Name='OpenChip' Style='{DynamicResource AccentButton}' Margin='0,0,8,0' Content='Open'/>
        <Button x:Name='CopyChip' Style='{DynamicResource Button}' Margin='0,0,8,0' Content='Copy to PC'/>
        <Button x:Name='RenameChip' Style='{DynamicResource IconButton}' duet:Design.Glyph='{DynamicResource Icon.Edit}' ToolTip='Rename' AutomationProperties.Name='Rename'/>
        <Button x:Name='DeleteChip' Style='{DynamicResource IconButton}' duet:Design.Glyph='{DynamicResource Icon.Trash}' ToolTip='Delete' AutomationProperties.Name='Delete'/>
      </StackPanel>
    </StackPanel>
    <Grid x:Name='EditRow' DockPanel.Dock='Top' Margin='0,12,0,0' Visibility='Collapsed'>
      <Grid.ColumnDefinitions><ColumnDefinition/><ColumnDefinition Width='Auto'/><ColumnDefinition Width='Auto'/></Grid.ColumnDefinitions>
      <TextBox x:Name='NameField' Style='{DynamicResource Field}' AutomationProperties.Name='Name'/>
      <Button x:Name='ConfirmEdit' Grid.Column='1' Style='{DynamicResource Button}' Margin='8,0,0,0'/>
      <Button x:Name='CancelEdit' Grid.Column='2' Style='{DynamicResource SubtleButton}' Content='Cancel'/>
    </Grid>
    <DockPanel x:Name='DeleteRow' DockPanel.Dock='Top' Margin='0,12,0,0' Visibility='Collapsed'>
      <Button x:Name='CancelDelete' DockPanel.Dock='Right' Style='{DynamicResource SubtleButton}' Content='Cancel'/>
      <Button x:Name='ConfirmDelete' DockPanel.Dock='Right' Style='{DynamicResource DangerButton}' Content='Move to recycle'/>
      <TextBlock x:Name='DeleteText' Style='{DynamicResource Body}' VerticalAlignment='Center' TextWrapping='Wrap'/>
    </DockPanel>
    <Button x:Name='MoreChip' DockPanel.Dock='Bottom' Style='{DynamicResource Chip}' HorizontalAlignment='Center' Margin='0,8,0,0' duet:Design.Glyph='{DynamicResource Icon.ArrowDown}' Content='Show more'/>
    <Grid Margin='0,8,0,0'>
      <ListBox x:Name='StorageList' Style='{DynamicResource List}' SelectionMode='Extended' AutomationProperties.Name='Phone storage'>
        <ListBox.ItemTemplate>
          <DataTemplate>
            <Grid MaxWidth='944'>
              <Grid.ColumnDefinitions><ColumnDefinition Width='30'/><ColumnDefinition/><ColumnDefinition Width='84'/><ColumnDefinition Width='110'/></Grid.ColumnDefinitions>
              <Path Data='{Binding Glyph}' Style='{DynamicResource Icon}' HorizontalAlignment='Left'/>
              <TextBlock Grid.Column='1' Text='{Binding DisplayName}' Style='{DynamicResource Body}' TextWrapping='NoWrap' TextTrimming='CharacterEllipsis'/>
              <TextBlock Grid.Column='2' Text='{Binding SizeText}' Style='{DynamicResource Muted}' TextAlignment='Right'/>
              <TextBlock Grid.Column='3' Text='{Binding DateText}' Style='{DynamicResource Muted}' TextAlignment='Right'/>
            </Grid>
          </DataTemplate>
        </ListBox.ItemTemplate>
      </ListBox>"
            + "<Grid VerticalAlignment='Top' IsHitTestVisible='False'>" + MessagesView.Skeletons("StorageSkeleton", 8) + @"</Grid>
      <ContentControl x:Name='EmptyFolder' Style='{DynamicResource Empty}' VerticalAlignment='Center' IsHitTestVisible='False'/>
    </Grid>
  </DockPanel>
</Border>
</Grid>", "ChooseButton", wide: true);

        readonly StorageBrowser storage;
        readonly ListBox list;
        readonly TextBox field;
        readonly PreviewPane preview;
        Editing editing;
        string crumbsFor;

        public FilesView(PhoneLink link, FilesFeature files) : base(link, new Feature[] { files }, Layout)
        {
            storage = files.Storage;
            list = Find<ListBox>("StorageList");
            field = Find<TextBox>("NameField");
            var split = Find<Grid>("PreviewSplit");
            var browser = Find<Border>("BrowserPanel");
            preview = new PreviewPane(link, split, browser, () => list.Focus(), Find<FrameworkElement>("ItemActions"), Find<Panel>("ActionBar"));
            Fill(split);
            Find<Button>("ChooseButton").Content = "Send files";
            Find<Button>("ChooseButton").ToolTip = Design.Tip("Send files to Downloads/Duet on your phone", null);
            Design.SetGlyph(Find<Button>("ChooseButton"), (Geometry)Design.Shared["Icon.Upload"]);
            Find<Button>("RefreshButton").ToolTip = Design.Tip("Refresh", "F5");
            Find<Button>("UpButton").ToolTip = Design.Tip("Up one folder", "Alt+Up");
            On("ChooseButton", files.ChooseFiles);
            var folder = new Button { Style = Look("Button"), Content = "Received files", Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
            Design.SetGlyph(folder, (Geometry)Design.Shared["Icon.Folder"]);
            DockPanel.SetDock(folder, Dock.Right);
            var titleRow = Find<DockPanel>("TitleRow");
            titleRow.Children.Insert(1, folder);
            folder.Click += (s, e) =>
            {
                Directory.CreateDirectory(FileTransfer.ReceiveFolder);
                Process.Start("explorer.exe", "\"" + FileTransfer.ReceiveFolder + "\"");
            };
            On("RefreshButton", () => _ = storage.Refresh());
            On("MoreChip", () => _ = storage.LoadMore());
            list.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler((s, e) =>
            {
                if (e.VerticalChange > 0 && e.VerticalOffset + e.ViewportHeight >= e.ExtentHeight - 2) _ = storage.LoadMore();
            }));
            On("UpButton", Up);
            On("OpenChip", () => _ = storage.Open(Selected[0]));
            On("CopyChip", () => _ = storage.CopyToPc(Selected));
            On("UploadChip", () => _ = storage.UploadChosen());
            On("RenameChip", () => Begin(Editing.Rename, Selected[0].DisplayName, "New name", "Rename"));
            On("NewFolderChip", () => Begin(Editing.NewFolder, "", "Folder name", "Create"));
            On("DeleteChip", () => Begin(Editing.Delete, null, null, null));
            On("ConfirmEdit", Commit);
            On("CancelEdit", () => Begin(Editing.None, null, null, null));
            On("ConfirmDelete", () =>
            {
                _ = storage.Delete(Selected);
                Begin(Editing.None, null, null, null);
            });
            On("CancelDelete", () => Begin(Editing.None, null, null, null));
            field.KeyDown += (s, e) =>
            {
                if (e.Key == Key.Enter) Commit();
                else if (e.Key == Key.Escape) Begin(Editing.None, null, null, null);
            };
            list.SelectionChanged += (s, e) =>
            {
                if (editing != Editing.NewFolder) editing = Editing.None;
                Refresh();
            };
            list.MouseDoubleClick += (s, e) =>
            {
                if (Selected.Count == 1) _ = storage.Open(Selected[0]);
            };
            list.KeyDown += (s, e) =>
            {
                if (editing != Editing.None) return;
                var chip = e.Key == Key.Enter ? "OpenChip" : e.Key == Key.Delete ? "DeleteChip" : e.Key == Key.F2 ? "RenameChip" : null;
                if (chip == null || !Find<Button>(chip).IsEnabled) return;
                Find<Button>(chip).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                e.Handled = true;
            };
            PreviewKeyDown += Keys;
            browser.DragOver += (s, e) =>
            {
                e.Effects = !storage.Busy && Link.IsConnected && e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
                e.Handled = true;
            };
            browser.Drop += (s, e) =>
            {
                if (e.Data.GetData(DataFormats.FileDrop) is string[] dropped) _ = storage.Upload(dropped);
                e.Handled = true;
            };
        }

        protected override void Shown()
        {
            preview.Watch();
            storage.Stale();
        }

        protected override void Hidden()
        {
            preview.Unwatch();
            preview.Select(null);
        }

        void Up() => _ = storage.Navigate(storage.Folder.Substring(0, Math.Max(1, storage.Folder.LastIndexOf('/'))));

        void Keys(object sender, KeyEventArgs e)
        {
            var key = e.Key == Key.System ? e.SystemKey : e.Key;
            if (key == Key.F5 && Find<Button>("RefreshButton").IsEnabled) _ = storage.Refresh();
            else if (key == Key.Up && Keyboard.Modifiers == ModifierKeys.Alt && Find<Button>("UpButton").IsEnabled) Up();
            else if (editing != Editing.None || !preview.HandleKey(e, MoveSelection)) return;
            e.Handled = true;
        }

        void MoveSelection(int step)
        {
            if (list.Items.Count == 0) return;
            list.SelectedIndex = Math.Max(0, Math.Min(list.Items.Count - 1, list.SelectedIndex + step));
            list.ScrollIntoView(list.SelectedItem);
        }

        List<StorageItem> Selected => list.SelectedItems.Cast<StorageItem>().ToList();

        void Begin(Editing next, string text, string hint, string confirm)
        {
            editing = next;
            if ((next == Editing.Rename || next == Editing.Delete) && preview.HidesList) preview.Close();
            if (text != null) field.Text = text;
            field.Tag = hint;
            Find<Button>("ConfirmEdit").Content = confirm;
            Refresh();
            if (next == Editing.Rename || next == Editing.NewFolder)
            {
                field.Focus();
                field.SelectAll();
            }
        }

        void Commit()
        {
            if (editing == Editing.Rename) _ = storage.Rename(Selected[0], field.Text);
            else if (editing == Editing.NewFolder) _ = storage.NewFolder(field.Text);
            Begin(Editing.None, null, null, null);
        }

        void BuildCrumbs()
        {
            crumbsFor = storage.Folder;
            var panel = Find<WrapPanel>("Crumbs");
            panel.Children.Clear();
            var path = "/";
            var parts = storage.Folder.Split(new[] { '/' }, System.StringSplitOptions.RemoveEmptyEntries);
            AddCrumb(panel, "Phone storage", path, parts.Length == 0);
            for (var index = 0; index < parts.Length; index++)
            {
                path = path == "/" ? "/" + parts[index] : path + "/" + parts[index];
                var separator = new System.Windows.Shapes.Path { Style = Look("Icon"), RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = new System.Windows.Media.RotateTransform(-90) };
                separator.SetResourceReference(System.Windows.Shapes.Path.DataProperty, "Icon.Chevron");
                separator.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "TextFaint");
                panel.Children.Add(separator);
                AddCrumb(panel, FileTransfer.SafeName(parts[index]), path, index == parts.Length - 1);
            }
        }

        void AddCrumb(WrapPanel panel, string name, string path, bool current)
        {
            var crumb = new Button { Content = name, Tag = path, Style = Look("SubtleButton"), Padding = new Thickness(8, 4, 8, 4) };
            crumb.SetResourceReference(Control.ForegroundProperty, current ? "Text" : "TextMuted");
            crumb.Click += (s, e) => _ = storage.Navigate((string)((Button)s).Tag);
            panel.Children.Add(crumb);
        }

        public override void Render()
        {
            var connected = Link.IsConnected;
            Show("ChooseButton", connected);
            if (connected) ShowEmpty(null);
            else ShowEmpty(LinkText.State(Link), "Connect your phone to browse its storage and send files.", "Folder");

            storage.EnsureLoaded();
            if (!ReferenceEquals(list.ItemsSource, storage.Items)) list.ItemsSource = storage.Items;
            if (crumbsFor != storage.Folder) BuildCrumbs();
            var selected = Selected;
            preview.Select(connected && selected.Count == 1 && !selected[0].IsFolder ? storage.Preview(selected[0]) : null);
            var idle = connected && !storage.Busy;
            var notice = connected ? storage.Notice : LinkText.State(Link);
            Text("BrowserNotice", notice ?? "");
            Show("BrowserNotice", !string.IsNullOrEmpty(notice));
            Find<Button>("RefreshButton").IsEnabled = idle;
            Find<Button>("UpButton").IsEnabled = idle && storage.Folder != "/";
            Find<Button>("OpenChip").IsEnabled = idle && selected.Count == 1;
            Find<Button>("CopyChip").IsEnabled = idle && selected.Count > 0 && selected.All(item => !item.IsFolder);
            Find<Button>("UploadChip").IsEnabled = idle;
            Find<Button>("RenameChip").IsEnabled = idle && selected.Count == 1;
            Find<Button>("NewFolderChip").IsEnabled = idle;
            Find<Button>("DeleteChip").IsEnabled = idle && selected.Count > 0;
            Show("ItemActions", selected.Count > 0);
            Show("EditRow", editing == Editing.Rename || editing == Editing.NewFolder);
            Show("DeleteRow", editing == Editing.Delete);
            if (editing == Editing.Delete) Text("DeleteText", (selected.Count == 1 ? "Move " + selected[0].DisplayName : "Move " + selected.Count + " items") + " to .Duet recycle on the phone? It stays there until you remove it.");
            var loading = storage.Items.Count == 0 && storage.Busy;
            Show("StorageSkeleton", loading);
            Find<ContentControl>("EmptyFolder").Content = "This folder is empty";
            Show("EmptyFolder", storage.Items.Count == 0 && !storage.Busy);
            Show("MoreChip", storage.Next != null);
            Find<Button>("MoreChip").IsEnabled = idle;
        }
    }
}
