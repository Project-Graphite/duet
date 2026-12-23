using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Duet.E2E
{
    sealed class BindingErrors : TraceListener
    {
        public readonly List<string> Seen = new List<string>();

        public override void Write(string message) => Seen.Add(message);


        public override void WriteLine(string message) => Seen.Add(message);
    }

    sealed partial class Harness
    {
        readonly BindingErrors bindingErrors = new BindingErrors();

        void WatchBindings()
        {
            PresentationTraceSources.Refresh();
            PresentationTraceSources.DataBindingSource.Listeners.Add(bindingErrors);
            PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Warning;
        }

        static FrameworkElement Root(MainWindow window) => (FrameworkElement)window.Content;

        static Page CurrentPage(MainWindow window) => (Page)((ContentControl)Root(window).FindName("PageHost")).Content;

        static T OnPage<T>(MainWindow window, string name) where T : class => CurrentPage(window).Resolve(name) as T;

        static void OpenAbout(MainWindow window)
        {
            Navigate(window, "Settings");
            ((SettingsPage)CurrentPage(window)).ShowAbout();
        }

        static RadioButton[] NavItems(MainWindow window) =>
            ((Panel)Root(window).FindName("Nav")).Children.OfType<RadioButton>().Concat(Descendants<RadioButton>((DependencyObject)Root(window).FindName("PhoneNav"))).Concat(new[] { (RadioButton)Root(window).FindName("SettingsNav") }).ToArray();

        static FeedRow Fed(MainWindow window, string key) => Descendants<FeedList>(CurrentPage(window)).Single().Row(key);

        static Button Chip(FeedRow row, string label) => Descendants<Button>(row).SingleOrDefault(button => Equals(button.Content, label));

        static void Navigate(MainWindow window, string label)
        {
            var item = NavItems(window).SingleOrDefault(nav => (string)nav.Content == label && nav.Visibility == Visibility.Visible);
            Expect(item != null, "a visible navigation item " + label + ", have " + string.Join(", ", NavItems(window).Where(nav => nav.Visibility == Visibility.Visible).Select(nav => nav.Content)));
            item.IsChecked = true;
        }

        static void Click(ButtonBase button) => button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

        static IEnumerable<T> Descendants<T>(DependencyObject parent) where T : DependencyObject =>
            LogicalTreeHelper.GetChildren(parent).OfType<DependencyObject>().SelectMany(child => (child is T match ? new[] { match } : new T[0]).Concat(Descendants<T>(child)));

        void ShowRail(MainWindow window, double width)
        {
            window.Fit(width / Design.Zoom.ScaleX, Root(window).ActualHeight);
            foreach (var part in new[] { "Rail", "Header" }) Remeasure((DependencyObject)Root(window).FindName(part));
        }

        static void Remeasure(DependencyObject node)
        {
            (node as UIElement)?.InvalidateMeasure();
            for (var i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++) Remeasure(VisualTreeHelper.GetChild(node, i));
        }

        void Snapshot(MainWindow window, string name, double width = 920, double minHeight = 680)
        {
            var root = Root(window);
            ShowRail(window, width);
            root.Measure(new Size(width, minHeight));
            root.Arrange(new Rect(0, 0, width, minHeight));
            for (var pass = 0; pass < 6; pass++) root.UpdateLayout();
            var host = (FrameworkElement)root.FindName("PageHost");
            var page = CurrentPage(window);
            page.Measure(new Size(host.ActualWidth, double.PositiveInfinity));
            var height = Math.Max(minHeight, Math.Ceiling(host.TranslatePoint(new Point(0, 0), root).Y + (page.DesiredSize.Height + 28) * Design.Zoom.ScaleY));
            root.Measure(new Size(width, height));
            root.Arrange(new Rect(0, 0, width, height));
            var settled = 0.0;
            for (var pass = 0; pass < 6; pass++)
            {
                settled = page.ActualHeight;
                root.UpdateLayout();
            }
            Expect(Math.Abs(settled - page.ActualHeight) < .5, "the page height of " + name + " to settle, got " + settled + " then " + page.ActualHeight);
            Expect(bindingErrors.Seen.Count == 0, "no binding errors while rendering " + name + ", got " + string.Join(" | ", bindingErrors.Seen));
            if (renders == null) return;
            var bitmap = new RenderTargetBitmap((int)width, (int)height, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(root);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            Directory.CreateDirectory(renders);
            using (var file = File.Create(Path.Combine(renders, name + ".png"))) encoder.Save(file);
        }

        void Snapshot(System.Windows.FrameworkElement element, string name, double width)
        {
            element.Measure(new Size(width, double.PositiveInfinity));
            element.Arrange(new Rect(0, 0, width, element.DesiredSize.Height));
            element.UpdateLayout();
            if (renders == null) return;
            var bitmap = new RenderTargetBitmap((int)width, (int)Math.Ceiling(element.DesiredSize.Height), 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(element);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            Directory.CreateDirectory(renders);
            using (var file = File.Create(Path.Combine(renders, name + ".png"))) encoder.Save(file);
        }

        async Task UiUnpaired()
        {
            var window = new MainWindow(link, features);
            try
            {
                Expect(CurrentPage(window) is PairPage, "the pair page when no phone is paired");
                Expect(NavItems(window).Where(nav => nav.Visibility == Visibility.Visible).Select(nav => (string)nav.Content).SequenceEqual(new[] { "Pair a phone", "Settings" }), "only Pair a phone and Settings without a phone");
                Expect(((TextBlock)Root(window).FindName("PhoneName")).Text == "Duet", "the header to say Duet without a phone");
                await Task.Delay(300);
                Snapshot(window, "01-unpaired-pair");
                Navigate(window, "Settings");
                Snapshot(window, "02-unpaired-settings");
            }
            finally
            {
                window.Close();
            }
        }
    }
}
