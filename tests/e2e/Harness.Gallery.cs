using System;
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
            var only = (Environment.GetEnvironmentVariable("DUET_GALLERY_ONLY") ?? "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries).Select(page => page.Trim()).ToList();
            layoutFailures.Clear();
            layoutSkipped.Clear();
            layoutElements = 0;
            layoutTexts = 0;
            try
            {
                foreach (var theme in new[] { "dark", "light" })
                {
                    Design.Use(theme);
                    var window = new MainWindow(link, features);
                    try
                    {
                        var pages = NavItems(window).Where(nav => nav.Visibility == Visibility.Visible).Select(nav => (string)nav.Content).Concat(new[] { "About" }).Where(page => only.Count == 0 || only.Contains(page, StringComparer.OrdinalIgnoreCase)).ToList();
                        foreach (var page in pages)
                        {
                            if (page == "About") ((ToggleButton)Root(window).FindName("AboutNav")).IsChecked = true;
                            else Navigate(window, page);
                            await Task.Yield();
                            var name = page.ToLowerInvariant().Replace(' ', '-');
                            Snapshot(window, name + "-" + theme + "-1024", 1024, 768);
                            Snapshot(window, name + "-" + theme + "-760", 760, 768);
                            CheckLayout(window, page, theme);
                            if (!(OnPage<ToggleButton>(window, "SettingsButton") is ToggleButton settings)) continue;
                            settings.IsChecked = true;
                            Click(settings);
                            Snapshot(window, name + "-settings-" + theme + "-1024", 1024, 768);
                            CheckLayout(window, page + " (settings panel)", theme);
                            settings.IsChecked = false;
                            Click(settings);
                        }
                        if (theme == "dark" && only.Count == 0) await FillCheck(window);
                        if (only.Count == 0 || only.Contains("Palette", StringComparer.OrdinalIgnoreCase))
                        {
                            var palette = (CommandPalette)Root(window).FindName("OverlayPalette");
                            palette.Open();
                            Snapshot(window, "palette-" + theme + "-1024", 1024, 768);
                            Snapshot(window, "palette-" + theme + "-760", 760, 768);
                            CheckLayout(window, "Command palette", theme);
                            palette.Close();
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
    }
}
