using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;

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
                        var pages = NavItems(window).Where(nav => nav.Visibility == Visibility.Visible).Select(nav => (string)nav.Content).Where(page => only.Count == 0 || only.Contains(page, StringComparer.OrdinalIgnoreCase)).ToList();
                        foreach (var page in pages)
                        {
                            Navigate(window, page);
                            await Task.Yield();
                            var name = page.ToLowerInvariant().Replace(' ', '-');
                            SnapshotWidths(window, name + "-" + theme);
                            CheckLayout(window, page, theme);
                            Snapshot(window, name + "-" + theme + "-2560", 2560, 1440);
                            CheckLayout(window, page + " at 2560", theme);
                        }
                        if (theme == "dark" && only.Count == 0) await FillCheck(window);
                        if (only.Count == 0 || only.Contains("Palette", StringComparer.OrdinalIgnoreCase))
                        {
                            var palette = (CommandPalette)Root(window).FindName("OverlayPalette");
                            palette.Open();
                            SnapshotWidths(window, "palette-" + theme);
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
