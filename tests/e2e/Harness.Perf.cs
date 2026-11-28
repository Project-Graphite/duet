using System;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace Duet.E2E
{
    sealed partial class Harness
    {
        async Task Perf()
        {
            var clock = Stopwatch.StartNew();
            var window = new MainWindow(link, features);
            try
            {
                Snapshot(window, "perf-first");
                var firstMs = clock.Elapsed.TotalMilliseconds;
                var pages = NavItems(window).Where(nav => nav.Visibility == System.Windows.Visibility.Visible).Select(nav => (string)nav.Content).ToList();
                clock.Restart();
                foreach (var page in pages)
                {
                    Navigate(window, page);
                    await dispatcher.InvokeAsync(() => { }, DispatcherPriority.Background);
                }
                var switchMs = clock.Elapsed.TotalMilliseconds / Math.Max(1, pages.Count);
                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();
                using (var process = Process.GetCurrentProcess())
                    Console.WriteLine("  perf: link and features " + startupMs.ToString("0") + " ms, first window " + firstMs.ToString("0") + " ms, page switch " + switchMs.ToString("0.0") + " ms over " + pages.Count + " pages, working set " + (process.WorkingSet64 / 1048576.0).ToString("0.0") + " MB, private " + (process.PrivateMemorySize64 / 1048576.0).ToString("0.0") + " MB, managed " + (GC.GetTotalMemory(true) / 1048576.0).ToString("0.0") + " MB");
            }
            finally
            {
                window.Close();
            }
        }
    }
}