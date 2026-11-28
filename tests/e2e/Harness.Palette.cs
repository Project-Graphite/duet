using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Duet.E2E
{
    sealed partial class Harness
    {
        static string[] PaletteRows(ListBox results) =>
            results.Items.OfType<PaletteRow>().Select(row => row.Entry != null ? row.Title : "# " + row.Title).ToArray();

        static string Selected(ListBox results) => (results.SelectedItem as PaletteRow)?.Entry?.Title;

        async Task UiPalette()
        {
            var window = new MainWindow(link, features);
            try
            {
                var palette = (CommandPalette)Root(window).FindName("OverlayPalette");
                Expect(palette != null && !palette.IsOpen, "a closed command palette in the main window");
                var content = (FrameworkElement)palette.Content;
                var query = (TextBox)content.FindName("Query");
                var results = (ListBox)content.FindName("Results");
                var shortcut = window.InputBindings.OfType<KeyBinding>().SingleOrDefault(binding => binding.Key == Key.K && binding.Modifiers == ModifierKeys.Control);
                Expect(shortcut != null, "Ctrl+K bound in the main window");
                Expect(((Button)Root(window).FindName("SearchButton")).ToolTip is StackPanel tip && tip.Children.OfType<TextBlock>().Any(text => text.Text == "Ctrl+K"), "the header search button to show Ctrl+K in its tooltip");
                ((RoutedCommand)shortcut.Command).Execute(null, window);
                var rows = PaletteRows(results);
                Expect(palette.IsOpen && rows.First() == "# Views" && rows.Contains("Overview") && rows.Contains("Settings") && rows.Contains("About") && rows.Contains("# Actions") && rows.Contains("Ring phone"), "Ctrl+K to open the palette with views and actions, got " + string.Join(", ", rows));
                Snapshot(window, "palette-open");
                var first = Selected(results);
                Expect(first == "Overview" && palette.Press(Key.Down) && Selected(results) != first && palette.Press(Key.Up) && Selected(results) == first, "Down and Up to move the selection, starting on " + first);
                query.Text = "sett";
                Expect(PaletteRows(results).Contains("Settings") && Selected(results) == "Settings", "typing to find the Settings view, got " + string.Join(", ", PaletteRows(results)));
                Expect(palette.Press(Key.Enter) && !palette.IsOpen && CurrentPage(window) is SettingsPage, "Enter to open the Settings view and close the palette");
                Navigate(window, "Overview");
                palette.Open();
                query.Text = "ring phone";
                Expect(PaletteRows(results).Contains("# Actions") && Selected(results) == "Ring phone", "typing to find the Ring phone action, got " + string.Join(", ", PaletteRows(results)));
                Expect(palette.Press(Key.Enter) && !palette.IsOpen, "Enter to run the action and close the palette");
                await PcSent("the ring request from the palette", message => message.Str("t") == "ring");
                palette.Open();
                query.Text = "ring phone";
                palette.Press(Key.Enter);
                await PcSent("the stop request from the palette", message => message.Str("t") == "stopRing");
                palette.Open();
                query.Text = "zzzzqq";
                Expect(Selected(results) == null && !palette.Press(Key.Enter) && ((UIElement)content.FindName("Nothing")).Visibility == Visibility.Visible && results.Visibility == Visibility.Collapsed, "an empty state and no selection when nothing matches");
                Snapshot(window, "palette-empty");
                Expect(palette.Press(Key.Escape) && !palette.IsOpen, "Esc to close the palette");
            }
            finally
            {
                window.Close();
            }
        }
    }
}
