using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls.Primitives;

namespace Duet.E2E
{
    sealed partial class Harness
    {
        async Task UiGallery()
        {
            try
            {
                foreach (var theme in new[] { "dark", "light" })
                {
                    Design.Use(theme);
                    var window = new MainWindow(link, features);
                    try
                    {
                        foreach (var page in NavItems(window).Where(nav => nav.Visibility == Visibility.Visible).Select(nav => (string)nav.Content).ToList())
                        {
                            Navigate(window, page);
                            await Task.Yield();
                            var name = "g-" + theme + "-" + page.ToLowerInvariant().Replace(' ', '-');
                            Snapshot(window, name);
                            if (!(OnPage<ToggleButton>(window, "SettingsButton") is ToggleButton settings)) continue;
                            settings.IsChecked = true;
                            Click(settings);
                            Snapshot(window, name + "-settings");
                        }
                        ((ToggleButton)Root(window).FindName("AboutNav")).IsChecked = true;
                        Snapshot(window, "g-" + theme + "-about");
                        Snapshot(window, "g-" + theme + "-narrow", 620);
                    }
                    finally
                    {
                        window.Close();
                    }
                }
            }
            finally
            {
                Design.Use("system");
            }
        }
    }
}