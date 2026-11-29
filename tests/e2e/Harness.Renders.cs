using System;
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
                            Snapshot(window, file + "-1024", 1024, 768);
                            if (theme == "dark") Snapshot(window, file + "-760", 760, 768);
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

        async Task FillCheck(MainWindow window)
        {
            var root = Root(window);
            var scroller = (ScrollViewer)root.FindName("Scroller");
            foreach (var page in new[] { "Messages", "Files", "Photos" })
            {
                Navigate(window, page);
                await Task.Yield();
                foreach (var height in new double[] { 480, 768, 1200 })
                {
                    ShowRail(window, 1024);
                    root.Measure(new Size(1024, height));
                    root.Arrange(new Rect(0, 0, 1024, height));
                    for (var pass = 0; pass < 6; pass++) root.UpdateLayout();
                    var shown = CurrentPage(window);
                    Expect(height == 480 ? shown.ActualHeight >= scroller.ViewportHeight - 2 : Math.Abs(shown.ActualHeight - scroller.ViewportHeight) <= 2, page + " to fill a " + height + " window, page " + shown.ActualHeight + " viewport " + scroller.ViewportHeight);
                }
            }
            ShowRail(window, 1024);
        }

        async Task RenderRelaySettings(string state, string address, bool open = false)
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
                        if (address != null) OnPage<TextBox>(window, "RelayAddress").Text = address;
                        if (open) OnPage<Expander>(window, "RelayDisclosure").IsExpanded = true;
                        Snapshot(window, "relay-settings-" + state + "-" + theme + "-1024", 1024, 768);
                        if (theme == "dark") Snapshot(window, "relay-settings-" + state + "-" + theme + "-760", 760, 768);
                        CheckLayout(window, "Settings relay " + state, theme);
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
