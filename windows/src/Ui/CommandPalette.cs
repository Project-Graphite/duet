using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;

namespace Duet
{
    sealed class PaletteRow
    {
        public string Title { get; set; }

        public string Detail { get; set; }

        public Geometry Glyph { get; set; }

        public bool Heading { get; set; }

        public PaletteEntry Entry { get; set; }

        public override string ToString() => string.IsNullOrEmpty(Detail) ? Title : Title + ", " + Detail;
    }

    sealed class CommandPalette : ContentControl
    {
        const string Layout = @"
<Grid x:Name='Scrim' Background='{DynamicResource Scrim}'>
  <Border x:Name='Card' MaxWidth='560' VerticalAlignment='Top' Margin='16,72,16,16' Padding='8' Background='{DynamicResource SurfaceRaised}' BorderBrush='{DynamicResource OutlineStrong}' BorderThickness='1' CornerRadius='12'>
    <DockPanel>
      <Border DockPanel.Dock='Top' Margin='0,0,0,8' BorderBrush='{DynamicResource OutlineStrong}' BorderThickness='1' CornerRadius='8'>
        <DockPanel>
          <Path DockPanel.Dock='Left' Style='{DynamicResource Icon}' Data='{DynamicResource Icon.Search}' Margin='12,0,0,0' VerticalAlignment='Center'/>
          <TextBox x:Name='Query' Style='{DynamicResource Field}' Tag='Search pages, actions and your phone' AutomationProperties.Name='Search'/>
        </DockPanel>
      </Border>
      <ContentControl x:Name='Nothing' DockPanel.Dock='Top' Style='{DynamicResource Empty}' Content='Nothing matches' Tag='Try a page, an action or part of a name.' Visibility='Collapsed'/>
      <ListBox x:Name='Results' Style='{DynamicResource List}' MaxHeight='380' AutomationProperties.Name='Results'>
        <ListBox.ItemTemplate>
          <DataTemplate>
            <DockPanel>
              <Path x:Name='icon' DockPanel.Dock='Left' Style='{DynamicResource Icon}' Data='{Binding Glyph}' Margin='0,0,12,0' VerticalAlignment='Center'/>
              <TextBlock x:Name='detail' DockPanel.Dock='Right' Style='{DynamicResource Muted}' Text='{Binding Detail}' TextTrimming='CharacterEllipsis' TextWrapping='NoWrap' VerticalAlignment='Center' Margin='12,0,0,0'/>
              <TextBlock x:Name='title' Style='{DynamicResource Body}' Text='{Binding Title}' TextTrimming='CharacterEllipsis' TextWrapping='NoWrap' VerticalAlignment='Center'/>
            </DockPanel>
            <DataTemplate.Triggers>
              <DataTrigger Binding='{Binding Heading}' Value='True'>
                <Setter TargetName='icon' Property='Visibility' Value='Collapsed'/>
                <Setter TargetName='detail' Property='Visibility' Value='Collapsed'/>
                <Setter TargetName='title' Property='Style' Value='{DynamicResource Muted}'/>
                <Setter TargetName='title' Property='Margin' Value='0,6,0,0'/>
              </DataTrigger>
            </DataTemplate.Triggers>
          </DataTemplate>
        </ListBox.ItemTemplate>
      </ListBox>
    </DockPanel>
  </Border>
</Grid>";

        static readonly Brush Fade = new LinearGradientBrush(new GradientStopCollection { new GradientStop(Colors.Black, 0.92), new GradientStop(Colors.Transparent, 1) }, 90);

        readonly FrameworkElement root;
        readonly Func<string, IEnumerable<Tuple<string, PaletteEntry>>> search;
        IInputElement previousFocus;
        bool closing;

        public CommandPalette(Func<string, IEnumerable<Tuple<string, PaletteEntry>>> search)
        {
            this.search = search;
            root = Design.Parse(Layout);
            Content = root;
            Visibility = Visibility.Collapsed;
            Focusable = false;
            ((Grid)root.FindName("Scrim")).MouseLeftButtonDown += (s, e) =>
            {
                if (e.OriginalSource == s) Close();
            };
            var heading = new DataTrigger { Binding = new Binding("Heading"), Value = true };
            heading.Setters.Add(new Setter(IsHitTestVisibleProperty, false));
            heading.Setters.Add(new Setter(FocusableProperty, false));
            var container = new Style(typeof(ListBoxItem), (Style)root.FindResource("Row"));
            container.Triggers.Add(heading);
            Results.ItemContainerStyle = container;
            Results.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler((s, e) => Results.OpacityMask = e.VerticalOffset + e.ViewportHeight < e.ExtentHeight - 1 ? Fade : null));
            Query.TextChanged += (s, e) => Fill(false);
            Query.PreviewKeyDown += (s, e) => e.Handled = Press(e.Key);
            Results.PreviewMouseLeftButtonUp += (s, e) =>
            {
                if ((e.OriginalSource as FrameworkElement)?.DataContext is PaletteRow row && row.Entry != null) Accept(row);
            };
        }

        TextBox Query => (TextBox)root.FindName("Query");

        ListBox Results => (ListBox)root.FindName("Results");

        public bool IsOpen => Visibility == Visibility.Visible && !closing;

        public void Open()
        {
            if (IsOpen) return;
            previousFocus = Keyboard.FocusedElement;
            closing = false;
            Query.Text = "";
            Visibility = Visibility.Visible;
            Design.Enter((UIElement)root.FindName("Scrim"));
            Design.Pop((UIElement)root.FindName("Card"));
            Fill(false);
            Query.Focus();
        }

        public void Refresh()
        {
            if (IsOpen) Fill(true);
        }

        public void Close()
        {
            if (!IsOpen) return;
            closing = true;
            previousFocus?.Focus();
            Design.Leave((UIElement)root.FindName("Scrim"), () =>
            {
                if (!closing) return;
                closing = false;
                Visibility = Visibility.Collapsed;
            });
        }

        public bool Press(Key key)
        {
            if (key == Key.Escape) Close();
            else if (key == Key.Down || key == Key.Up) Move(key == Key.Down ? 1 : -1);
            else if (key == Key.Enter && Results.SelectedItem is PaletteRow row) Accept(row);
            else return false;
            return true;
        }

        void Move(int step)
        {
            var entries = Results.Items.OfType<PaletteRow>().Where(row => row.Entry != null).ToList();
            if (entries.Count == 0) return;
            var next = entries[(Math.Max(0, entries.IndexOf(Results.SelectedItem as PaletteRow)) + step + entries.Count) % entries.Count];
            Results.SelectedItem = next;
            Results.ScrollIntoView(next);
        }

        void Accept(PaletteRow row)
        {
            Close();
            row.Entry.Open();
        }

        IEnumerable<PaletteRow> Rows()
        {
            var group = (string)null;
            foreach (var found in search(Query.Text.Trim()))
            {
                if (found.Item1 != group)
                {
                    group = found.Item1;
                    yield return new PaletteRow { Title = group, Heading = true };
                }
                yield return new PaletteRow { Title = found.Item2.Title, Detail = found.Item2.Detail, Glyph = found.Item2.Glyph, Entry = found.Item2 };
            }
        }

        void Fill(bool keep)
        {
            var list = Results;
            var rows = Rows().ToList();
            if (keep && rows.Select(row => row.ToString()).SequenceEqual(list.Items.OfType<PaletteRow>().Select(row => row.ToString()))) return;
            var chosen = keep ? list.SelectedItem?.ToString() : null;
            list.Items.Clear();
            foreach (var row in rows) list.Items.Add(row);
            ((UIElement)root.FindName("Nothing")).Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            list.Visibility = rows.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
            var entries = rows.Where(row => row.Entry != null).ToList();
            list.SelectedItem = entries.Find(row => row.ToString() == chosen) ?? entries.FirstOrDefault();
        }
    }
}
