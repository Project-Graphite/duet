using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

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

        const string Layout = @"
<StackPanel>
  <TextBlock Style='{DynamicResource PageTitle}' Text='Files'/>
  <Border x:Name='BrowserPanel' Style='{DynamicResource Panel}' AllowDrop='True'>
    <StackPanel>
      <DockPanel>
        <Button x:Name='RefreshButton' DockPanel.Dock='Right' Style='{DynamicResource IconButton}' duet:Design.Glyph='{DynamicResource Icon.Refresh}' ToolTip='Refresh' AutomationProperties.Name='Refresh'/>
        <Button x:Name='UpButton' DockPanel.Dock='Left' Style='{DynamicResource IconButton}' duet:Design.Glyph='{DynamicResource Icon.Back}' ToolTip='Up one folder' AutomationProperties.Name='Up one folder'/>
        <WrapPanel x:Name='Crumbs' VerticalAlignment='Center' Margin='4,0,0,0'/>
      </DockPanel>
      <TextBlock x:Name='BrowserNotice' Style='{DynamicResource Muted}' Margin='0,4,0,0'/>
      <WrapPanel Margin='0,12,0,0'>
        <Button x:Name='OpenChip' Style='{DynamicResource Chip}' duet:Design.Glyph='{DynamicResource Icon.Eye}' Content='Open'/>
        <Button x:Name='CopyChip' Style='{DynamicResource Chip}' duet:Design.Glyph='{DynamicResource Icon.Download}' Content='Copy to PC'/>
        <Button x:Name='UploadChip' Style='{DynamicResource Chip}' duet:Design.Glyph='{DynamicResource Icon.Upload}' Content='Upload here'/>
        <Button x:Name='RenameChip' Style='{DynamicResource Chip}' duet:Design.Glyph='{DynamicResource Icon.Edit}' Content='Rename'/>
        <Button x:Name='NewFolderChip' Style='{DynamicResource Chip}' duet:Design.Glyph='{DynamicResource Icon.Plus}' Content='New folder'/>
        <Button x:Name='DeleteChip' Style='{DynamicResource Chip}' duet:Design.Glyph='{DynamicResource Icon.Trash}' Content='Delete'/>
      </WrapPanel>
      <Grid x:Name='EditRow' Margin='0,0,0,12' Visibility='Collapsed'>
        <Grid.ColumnDefinitions><ColumnDefinition/><ColumnDefinition Width='Auto'/><ColumnDefinition Width='Auto'/></Grid.ColumnDefinitions>
        <TextBox x:Name='NameField' Style='{DynamicResource Field}' AutomationProperties.Name='Name'/>
        <Button x:Name='ConfirmEdit' Grid.Column='1' Style='{DynamicResource AccentButton}' Margin='8,0,0,0'/>
        <Button x:Name='CancelEdit' Grid.Column='2' Style='{DynamicResource SubtleButton}' Content='Cancel'/>
      </Grid>
      <DockPanel x:Name='DeleteRow' Margin='0,0,0,12' Visibility='Collapsed'>
        <Button x:Name='CancelDelete' DockPanel.Dock='Right' Style='{DynamicResource SubtleButton}' Content='Keep'/>
        <Button x:Name='ConfirmDelete' DockPanel.Dock='Right' Style='{DynamicResource DangerButton}' Content='Move to recycle'/>
        <TextBlock x:Name='DeleteText' Style='{DynamicResource Body}' VerticalAlignment='Center' TextWrapping='Wrap'/>
      </DockPanel>
      <Grid>
        <ListBox x:Name='StorageList' Height='340' SelectionMode='Extended' Background='Transparent' BorderThickness='0' ItemContainerStyle='{DynamicResource Row}'
                 VirtualizingPanel.IsVirtualizing='True' VirtualizingPanel.VirtualizationMode='Recycling' ScrollViewer.HorizontalScrollBarVisibility='Disabled' AutomationProperties.Name='Phone storage'>
          <ListBox.Template>
            <ControlTemplate TargetType='ListBox'><ScrollViewer Style='{DynamicResource Scroller}' Focusable='False'><ItemsPresenter/></ScrollViewer></ControlTemplate>
          </ListBox.Template>
          <ListBox.ItemTemplate>
            <DataTemplate>
              <Grid>
                <Grid.ColumnDefinitions><ColumnDefinition Width='30'/><ColumnDefinition/><ColumnDefinition Width='84'/><ColumnDefinition Width='110'/></Grid.ColumnDefinitions>
                <Path Data='{Binding Glyph}' Style='{DynamicResource Icon}' Stroke='{DynamicResource Accent}' HorizontalAlignment='Left'/>
                <TextBlock Grid.Column='1' Text='{Binding DisplayName}' Style='{DynamicResource Body}' TextTrimming='CharacterEllipsis'/>
                <TextBlock Grid.Column='2' Text='{Binding SizeText}' Style='{DynamicResource Muted}' TextAlignment='Right'/>
                <TextBlock Grid.Column='3' Text='{Binding DateText}' Style='{DynamicResource Muted}' TextAlignment='Right'/>
              </Grid>
            </DataTemplate>
          </ListBox.ItemTemplate>
        </ListBox>
        <ContentControl x:Name='EmptyFolder' Style='{DynamicResource Empty}' VerticalAlignment='Center' IsHitTestVisible='False'/>
      </Grid>
      <Button x:Name='MoreChip' Style='{DynamicResource Chip}' HorizontalAlignment='Center' Margin='0,8,0,0' duet:Design.Glyph='{DynamicResource Icon.ArrowUp}' Content='Show more'/>
    </StackPanel>
  </Border>
  <Grid Margin='0,0,0,16'>
    <Rectangle RadiusX='12' RadiusY='12' Stroke='{DynamicResource Outline}' StrokeThickness='1.5' StrokeDashArray='4 3' Fill='{DynamicResource Surface}'/>
    <StackPanel Margin='24,32' HorizontalAlignment='Center'>
      <TextBlock x:Name='DropTitle' Style='{DynamicResource Headline}' TextAlignment='Center'/>
      <TextBlock x:Name='DropText' Style='{DynamicResource Muted}' TextAlignment='Center' Margin='0,6,0,0'/>
      <Button x:Name='ChooseButton' Style='{DynamicResource Button}' HorizontalAlignment='Center' Margin='0,16,0,0' Content='Choose files…'/>
    </StackPanel>
  </Grid>
  <Border Style='{DynamicResource Panel}'>
    <StackPanel>
      <TextBlock Style='{DynamicResource Headline}' Text='From your phone'/>
      <TextBlock x:Name='ReceiveText' Style='{DynamicResource Muted}' Margin='0,4,0,0'/>
      <Button x:Name='FolderButton' Style='{DynamicResource Button}' Margin='0,16,0,0' Content='Open the folder'/>
    </StackPanel>
  </Border>
</StackPanel>";

        readonly StorageBrowser storage;
        readonly ListBox list;
        readonly TextBox field;
        Editing editing;
        string crumbsFor;

        public FilesView(PhoneLink link, FilesFeature files) : base(link, new Feature[] { files }, Layout)
        {
            storage = files.Storage;
            list = Find<ListBox>("StorageList");
            field = Find<TextBox>("NameField");
            On("ChooseButton", files.ChooseFiles);
            On("FolderButton", () =>
            {
                Directory.CreateDirectory(FileTransfer.ReceiveFolder);
                Process.Start("explorer.exe", "\"" + FileTransfer.ReceiveFolder + "\"");
            });
            Text("ReceiveText", FileTransfer.ReceiveFolder);
            On("RefreshButton", () => _ = storage.Refresh());
            On("MoreChip", () => _ = storage.LoadMore());
            list.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler((s, e) =>
            {
                if (e.VerticalChange > 0 && e.VerticalOffset + e.ViewportHeight >= e.ExtentHeight - 2) _ = storage.LoadMore();
            }));
            On("UpButton", () => _ = storage.Navigate(storage.Folder.Substring(0, Math.Max(1, storage.Folder.LastIndexOf('/')))));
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
            var browser = Find<Border>("BrowserPanel");
            browser.DragOver += (s, e) =>
            {
                e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
                e.Handled = true;
            };
            browser.Drop += (s, e) =>
            {
                if (e.Data.GetData(DataFormats.FileDrop) is string[] dropped) _ = storage.Upload(dropped);
                e.Handled = true;
            };
        }

        protected override void Shown() => storage.Stale();

        List<StorageItem> Selected => list.SelectedItems.Cast<StorageItem>().ToList();

        void Begin(Editing next, string text, string hint, string confirm)
        {
            editing = next;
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
            Text("DropTitle", connected ? "Drop files here" : LinkText.State(Link));
            Text("DropText", connected ? "To Downloads/Duet on " + Link.Phone.Name : "");
            Show("ChooseButton", connected);

            storage.EnsureLoaded();
            if (!ReferenceEquals(list.ItemsSource, storage.Items)) list.ItemsSource = storage.Items;
            if (crumbsFor != storage.Folder) BuildCrumbs();
            var selected = Selected;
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
            Show("EditRow", editing == Editing.Rename || editing == Editing.NewFolder);
            Show("DeleteRow", editing == Editing.Delete);
            if (editing == Editing.Delete) Text("DeleteText", (selected.Count == 1 ? "Move " + selected[0].DisplayName : "Move " + selected.Count + " items") + " to .Duet recycle on the phone? It stays there until you remove it.");
            Find<ContentControl>("EmptyFolder").Content = connected ? "This folder is empty" : "Connect your phone to browse its storage";
            Show("EmptyFolder", storage.Items.Count == 0 && !storage.Busy);
            Show("MoreChip", storage.Next != null);
            Find<Button>("MoreChip").IsEnabled = idle;
        }
    }
}
