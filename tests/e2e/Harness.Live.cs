using System;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace Duet.E2E
{
    sealed partial class Harness
    {
        async Task UiLive()
        {
            var notifications = Of<NotificationsFeature>();
            notifications.Mirror.Set(true);
            notifications.Clear();
            link.Settings.WindowPlacement = null;
            var window = new MainWindow(link, features) { WindowStartupLocation = WindowStartupLocation.Manual, Left = -9000, Top = 0, Width = 1240, Height = 800, ShowInTaskbar = false, ShowActivated = false };
            window.Show();
            try
            {
                var feed = Descendants<FeedList>(CurrentPage(window)).Single();
                await Until("the line under Home", () => MarkOffset(window) < 1, 5);

                PhoneNotifies("live", "com.chat", "Chatty", "Sam", "Are you coming tonight?", PhoneAction("reply", "Reply", true));
                await Until("the new row unrolled", () => feed.Row("notification live") is FeedRow arrived && Unrolled((Fold)arrived.Parent), 5);
                var row = feed.Row("notification live");
                if (row.Body.IsOpen) Click(row.OpenButton);
                await Until("the reply box folded away", () => row.Body.Visibility == Visibility.Collapsed, 5);
                Click(row.OpenButton);
                await Until("the reply box unfolded", () => row.Body.IsOpen && row.ReplyBox.IsVisible && Unrolled(row.Body), 5);
                fakeSession.Write(Json.Message("notificationRemoved", "key", "live"));
                await Until("the removed row gone", () => feed.Row("notification live") == null && !feed.Children.OfType<Fold>().Any(fold => fold.Child == row), 5);

                foreach (var width in new[] { 1240.0, 800.0, 1900.0 })
                {
                    window.Width = width;
                    foreach (var item in NavItems(window).Where(nav => nav.Visibility == Visibility.Visible).ToList())
                    {
                        var clock = Stopwatch.StartNew();
                        item.IsChecked = true;
                        await dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                        Console.WriteLine("  " + width + " " + item.Content + " " + clock.ElapsedMilliseconds + " ms");
                        await Until("the line under " + item.Content, () => MarkOffset(window) < 1, 5);
                        await Until(item.Content + " to settle", () => Descendants<FrameworkElement>(CurrentPage(window)).All(part => !part.IsVisible || (part.Opacity > 0 || part.Parent is ActionRow) && Still(part)), 5);
                    }
                }
                Navigate(window, "Phone");
                await Until("the Phone page", () => CurrentPage(window).IsVisible, 5);
                Expect(!OnPage<Button>(window, "StopPcButton").IsVisible, "no ringing banner on the Phone page while nothing rings");
                Navigate(window, "Home");
            }
            finally
            {
                window.Close();
            }
        }

        static bool Unrolled(Fold fold) => fold.ActualHeight > 0 && Math.Abs(fold.ActualHeight - fold.Child.DesiredSize.Height) < 1;

        static bool Still(FrameworkElement part) => !(part.RenderTransform is TranslateTransform shift) || Math.Abs(shift.Y) < 0.5;

        static double MarkOffset(MainWindow window)
        {
            var root = Root(window);
            var mark = (FrameworkElement)root.FindName("TabMark");
            var chosen = ((Panel)root.FindName("Nav")).Children.OfType<RadioButton>().SingleOrDefault(tab => tab.IsChecked == true);
            if (chosen == null) return mark.Visibility == Visibility.Visible ? double.MaxValue : 0;
            if (mark.Visibility != Visibility.Visible) return double.MaxValue;
            var middle = mark.TranslatePoint(new Point(mark.ActualWidth / 2, 0), root).X;
            return Math.Abs(middle - chosen.TranslatePoint(new Point(chosen.ActualWidth / 2, 0), root).X);
        }
    }
}
