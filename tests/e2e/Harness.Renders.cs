using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace Duet.E2E
{
    sealed partial class Harness
    {
        async Task RenderPages(string name, params string[] pages)
        {
            layoutFailures.Clear();
            try
            {
                foreach (var theme in new[] { "dark", "light" })
                {
                    Design.Use(theme);
                    var window = new MainWindow(link, features);
                    try
                    {
                        foreach (var page in pages)
                        {
                            Navigate(window, page);
                            await Task.Yield();
                            var file = name + "-" + page.ToLowerInvariant().Replace(' ', '-') + "-" + theme;
                            SnapshotWidths(window, file);
                            CheckLayout(window, name + " " + page, theme);
                        }
                    }
                    finally
                    {
                        window.Close();
                    }
                }
            }
            finally
            {
                Design.Use("dark");
            }
            ReportLayout();
        }

        void SnapshotWidths(MainWindow window, string name)
        {
            foreach (var width in new double[] { 1024, 760, 1600, 2560 }) Snapshot(window, name + "-" + width, width, width >= 2560 ? 1440 : width >= 1600 ? 900 : 768);
        }

        async Task FillCheck(MainWindow window)
        {
            var root = Root(window);
            var scroller = (ScrollViewer)root.FindName("Scroller");
            foreach (var page in new[] { "Messages", "Files", "Photos", "Calls", "Notifications" })
            {
                Navigate(window, page);
                await Task.Yield();
                foreach (var size in new[] { new Size(1024, 480), new Size(1024, 768), new Size(1024, 1200), new Size(2560, 1440) }.Where(size => page != "Notifications" || size.Width >= 1040))
                {
                    var height = size.Height;
                    ShowRail(window, size.Width);
                    root.Measure(size);
                    root.Arrange(new Rect(size));
                    for (var pass = 0; pass < 6; pass++) root.UpdateLayout();
                    var shown = CurrentPage(window);
                    Expect(height == 480 ? shown.ActualHeight >= scroller.ViewportHeight - 2 : Math.Abs(shown.ActualHeight - scroller.ViewportHeight) <= 2, page + " to fill a " + height + " window, page " + shown.ActualHeight + " viewport " + scroller.ViewportHeight);
                }
            }
            ShowRail(window, 1024);
        }

        async Task RenderAwaySettings(string state, string address, bool open = false)
        {
            layoutFailures.Clear();
            try
            {
                foreach (var theme in new[] { "dark", "light" })
                {
                    Design.Use(theme);
                    var window = new MainWindow(link, features);
                    try
                    {
                        Navigate(window, "Settings");
                        await Task.Yield();
                        if (address != null) OnPage<TextBox>(window, "AwayAddress").Text = address;
                        if (open) OnPage<Expander>(window, "AwayDisclosure").IsExpanded = true;
                        SnapshotWidths(window, "away-settings-" + state + "-" + theme);
                        CheckLayout(window, "Settings Away " + state, theme);
                    }
                    finally
                    {
                        window.Close();
                    }
                }
            }
            finally
            {
                Design.Use("dark");
            }
            ReportLayout();
        }
    }
}
