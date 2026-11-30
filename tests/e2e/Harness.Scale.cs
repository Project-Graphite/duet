using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Duet.E2E
{
    sealed partial class Harness
    {
        void Lay(MainWindow window, double width, double height)
        {
            var root = Root(window);
            ShowRail(window, width);
            root.Measure(new Size(width, height));
            root.Arrange(new Rect(0, 0, width, height));
            for (var pass = 0; pass < 6; pass++) root.UpdateLayout();
        }

        static int Columns(Panel panel) =>
            panel.Children.Cast<UIElement>().Where(child => child.Visibility == Visibility.Visible).Select(child => Math.Round(LayoutInformation.GetLayoutSlot((FrameworkElement)child).X)).Distinct().Count();

        void PreviewPaneRules()
        {
            var left = new Border();
            var split = new Grid();
            split.Children.Add(left);
            var pane = new PreviewPane(link, split, left, () => { });
            pane.Select(new PreviewFile { Key = "scale", Name = "example", Kind = PreviewKind.Other });
            foreach (var width in new double[] { 900, 1600, 2560 })
            {
                split.Measure(new Size(width, 400));
                split.Arrange(new Rect(0, 0, width, 400));
                split.UpdateLayout();
                Expect(Math.Abs(pane.ActualWidth + 12 - Math.Max(PreviewPane.MinimumWidth, width * .4)) < 1, "the preview pane to take 40 percent of " + width + ", got " + pane.ActualWidth);
            }
            split.Measure(new Size(760, 400));
            split.Arrange(new Rect(0, 0, 760, 400));
            split.UpdateLayout();
            Expect(pane.ActualWidth + 12 >= PreviewPane.MinimumWidth, "the preview pane never under 360 pixels");
            split.Measure(new Size(2560, 400));
            split.Arrange(new Rect(0, 0, 2560, 400));
            split.UpdateLayout();
            Click(Descendants<Button>(pane).Single(button => Equals(button.ToolTip, "Expand preview")));
            split.UpdateLayout();
            Expect(pane.IsExpanded && left.Visibility == Visibility.Collapsed && Math.Abs(pane.ActualWidth - 2560) < 1, "Expand to cover the whole area, got " + pane.ActualWidth);
            using (var source = new HwndSource(new HwndSourceParameters("duet-scale-test") { ParentWindow = new IntPtr(-3) }))
            {
                KeyEventArgs Escape() => new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, Key.Escape) { RoutedEvent = Keyboard.KeyDownEvent };
                Expect(pane.HandleKey(Escape(), step => { }) && !pane.IsExpanded && pane.IsOpen, "the first Escape to return to the pane");
                split.UpdateLayout();
                Expect(left.Visibility == Visibility.Visible, "the list to come back");
                Expect(pane.HandleKey(Escape(), step => { }) && !pane.IsOpen, "the second Escape to close the preview");
            }
        }

        async Task PreviewPoster()
        {
            var path = Path.GetTempFileName();
            File.WriteAllBytes(path, new byte[8]);
            var left = new Border();
            var split = new Grid();
            split.Children.Add(left);
            var pane = new PreviewPane(link, split, left, () => { });
            try
            {
                var bitmap = BitmapSource.Create(2, 2, 96, 96, PixelFormats.Bgr24, null, new byte[16], 8);
                bitmap.Freeze();
                pane.Select(new PreviewFile { Key = "poster", Name = "clip.mp4", Kind = PreviewKind.Media, Extension = ".mp4", FindExisting = (id, thumbnail) => path, Poster = () => Task.FromResult<ImageSource>(bitmap) });
                await Until("the video poster", () => pane.HasContent && Descendants<Image>(pane).Any(image => image.Visibility == Visibility.Visible && image.Source == bitmap), 5);
            }
            finally
            {
                pane.Close();
                File.Delete(path);
            }
        }

        async Task UiScale()
        {
            layoutFailures.Clear();
            layoutSkipped.Clear();
            var settings = link.Settings;
            var window = new MainWindow(link, features);
            try
            {
                Navigate(window, "Photos");
                await Task.Yield();
                Of<PhotosFeature>().Select(null);
                var gallery = (PhotosView)CurrentPage(window);
                Lay(window, 1024, 768);
                gallery.Refresh();
                var narrow = gallery.Columns;
                var narrowSize = gallery.TileSize;
                Lay(window, 2560, 1440);
                gallery.Refresh();
                Expect(gallery.Columns >= narrow + 4 && narrowSize >= 150 && narrowSize <= 220 && gallery.TileSize >= 150 && gallery.TileSize <= 220, "more Photos columns on a wide window with tiles between 150 and 220, got " + narrow + " then " + gallery.Columns + " at " + narrowSize + " and " + gallery.TileSize);

                var fill = OnPage<DockPanel>(window, "Gallery");
                Expect(fill.ActualHeight > 1000, "the Photos area to fill a 1440 high window, got " + fill.ActualHeight + " page " + CurrentPage(window).ActualHeight + " viewport " + ((ScrollViewer)Root(window).FindName("Scroller")).ViewportHeight + " root " + Root(window).ActualHeight);
                Snapshot(window, "scale-photos-fill", 2560, 1440);
                Expect(fill.ActualHeight > 1000, "the Photos area to fill after a snapshot, got " + fill.ActualHeight);

                Navigate(window, "Overview");
                Lay(window, 1024, 768);
                var narrowDashboard = Columns(OnPage<DashboardPanel>(window, "Widgets"));
                Lay(window, 2560, 1440);
                Expect(Columns(OnPage<DashboardPanel>(window, "Widgets")) > narrowDashboard, "the dashboard to use more columns on a wide window");

                foreach (var page in new[] { "Settings", "Screen" })
                {
                    Navigate(window, page);
                    Lay(window, 1024, 768);
                    var flow = OnPage<SectionFlow>(window, "Body");
                    Expect(Columns(flow) == 1 && flow.Children.Cast<FrameworkElement>().All(child => LayoutInformation.GetLayoutSlot(child).Width <= 760.5), page + " to stay one column of at most 760 pixels at 1024, got " + Columns(flow) + " columns, widths " + string.Join("/", flow.Children.Cast<FrameworkElement>().Select(child => LayoutInformation.GetLayoutSlot(child).Width)) + " in " + flow.ActualWidth);
                    Lay(window, 2560, 1440);
                    var columns = Columns(flow);
                    Expect(columns >= 2 && columns <= 3 && flow.Children.Cast<FrameworkElement>().Where(child => child.Visibility == Visibility.Visible).All(child => LayoutInformation.GetLayoutSlot(child).Width >= 479.5 && LayoutInformation.GetLayoutSlot(child).Width <= 760.5), page + " to flow into two or three columns between 480 and 760 pixels at 2560, got " + columns);
                }

                PreviewPaneRules();
                await PreviewPoster();

                Design.UseInterfaceSize(100);
                var root = Root(window);
                Lay(window, 1024, 768);
                Expect(((FrameworkElement)root.FindName("Rail")).MinWidth == 184 && window.MinWidth == 560, "the labelled rail at 100 percent");
                Action<Key, ModifierKeys> step = (key, modifiers) => ((RoutedCommand)window.InputBindings.OfType<KeyBinding>().Single(binding => binding.Key == key && binding.Modifiers == modifiers).Command).Execute(null, window);
                step(Key.OemPlus, ModifierKeys.Control);
                Expect(Design.InterfaceSize == 110 && settings.InterfaceSize == 110 && Settings.Load().InterfaceSize == 110, "Ctrl+Plus to step to 110 and save it");
                step(Key.Add, ModifierKeys.Control);
                step(Key.OemPlus, ModifierKeys.Control | ModifierKeys.Shift);
                step(Key.OemPlus, ModifierKeys.Control);
                Expect(Design.InterfaceSize == 150 && Math.Abs(Design.Zoom.ScaleX - 1.5) < .001, "the steps to stop at 150, got " + Design.InterfaceSize);
                Lay(window, 1024, 768);
                Expect(((FrameworkElement)root.FindName("Rail")).MinWidth == 60 && window.MinWidth == 840 && Math.Abs(root.ActualWidth - 1024 / 1.5) < 1, "the rail and the minimum size to follow the scaled width, got " + root.ActualWidth);
                step(Key.OemMinus, ModifierKeys.Control);
                step(Key.Subtract, ModifierKeys.Control);
                Expect(Design.InterfaceSize == 110, "Ctrl+Minus to step down, got " + Design.InterfaceSize);
                step(Key.NumPad0, ModifierKeys.Control);
                Expect(Design.InterfaceSize == 100 && Settings.Load().InterfaceSize == 100, "Ctrl+0 to return to 100");
                step(Key.D0, ModifierKeys.Control);
                Navigate(window, "Settings");
                settings.UseInterfaceSize(125);
                var radios = OnPage<Panel>(window, "InterfaceOptions").Children.OfType<RadioButton>().ToList();
                Expect(radios.Count == 5 && radios.Single(radio => radio.IsChecked == true).Content.Equals("125%"), "the Settings choice to follow the size");
                Design.UseInterfaceSize(Settings.Load().InterfaceSize);
                Expect(Design.InterfaceSize == 125, "the saved size to come back at the next start");
                settings.UseInterfaceSize(100);

                window.SaveBounds(new Rect(40, 50, 900, 700), true);
                var restored = new MainWindow(link, features);
                try
                {
                    Expect(restored.Left == 40 && restored.Top == 50 && restored.Width == 900 && restored.Height == 700 && restored.WindowState == WindowState.Maximized, "the window to reopen where it was, got " + restored.Left + "," + restored.Top + " " + restored.Width + "x" + restored.Height);
                }
                finally
                {
                    restored.Close();
                }
                window.SaveBounds(new Rect(-30000, -30000, 900, 700), false);
                var offscreen = new MainWindow(link, features);
                try
                {
                    Expect(!MainWindow.OnScreen(-30000, -30000, 900, 700) && offscreen.WindowStartupLocation == WindowStartupLocation.CenterScreen && offscreen.Width == Math.Min(1080, SystemParameters.WorkArea.Width), "an off-screen rectangle to fall back to the default size and place");
                }
                finally
                {
                    offscreen.Close();
                }
                window.SaveBounds(new Rect(0, 0, 0, 0), false);

                foreach (var size in new[] { 90, 150 })
                {
                    Design.UseInterfaceSize(size);
                    foreach (var page in new[] { "Overview", "Settings", "Photos", "Messages", "Screen", "Files" })
                    {
                        Navigate(window, page);
                        await Task.Yield();
                        foreach (var width in new double[] { 1024, 2560 }) Snapshot(window, "scale" + size + "-" + page.ToLowerInvariant() + "-" + width, width, width >= 2560 ? 1440 : 768);
                        CheckLayout(window, page + " at " + size + "%", "dark");
                    }
                }
            }
            finally
            {
                Design.UseInterfaceSize(100);
                settings.InterfaceSize = 100;
                window.Close();
            }
            ReportLayout();
        }

    }
}
