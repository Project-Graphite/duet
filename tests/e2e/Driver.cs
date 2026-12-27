using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Threading;

namespace Duet.E2E
{
    static class Driver
    {
        [STAThread]
        static int Main(string[] args)
        {
            if (args.Length == 1 && args[0] == Workshop.Word)
            {
                Workshop.Run();
                return 0;
            }
            var options = Enumerable.Range(0, args.Length / 2).ToDictionary(i => args[2 * i].TrimStart('-'), i => args[2 * i + 1]);
            Log.DataDir = options["data"];
            NativeMedia.Headless = true;
            Discovery.LoopbackPort = Discovery.Port;
            UpdateFeature.Source = new UpdateSource { Api = "http://127.0.0.1:9/", Scheme = "http", AssetHosts = new[] { "127.0.0.1" }, Installed = "1.3.1" };
            UpdateFeature.Starter = info => throw new InvalidOperationException("a test tried to start " + info.FileName);
            Environment.SetEnvironmentVariable("BEACON_HOME", System.IO.Path.Combine(options["data"], "beacon"));
            Environment.SetEnvironmentVariable("LATTICE_DATA", System.IO.Path.Combine(options["data"], "lattice"));
            Environment.SetEnvironmentVariable("GRAPHITE_DATA", System.IO.Path.Combine(options["data"], "graphite"));
            Environment.SetEnvironmentVariable("GRAPHITE_MODS", System.IO.Path.Combine(options["data"], "graphite-mods"));
            ModsFeature.Elsewhere["catalogues"] = new object[0];
            ModsFeature.Elsewhere["github"] = "https://127.0.0.1:9";
            var dispatcher = Dispatcher.CurrentDispatcher;
            var harness = new Harness(dispatcher, options.TryGetValue("adb", out var adb) ? new Phone(adb, options["serial"], options["apk"]) : null, options["native"], options.TryGetValue("renders", out var renders) ? renders : null, options["relay"], options.TryGetValue("agents", out var agents) ? agents : null);
            dispatcher.UnhandledException += (s, e) =>
            {
                harness.Unhandled.Add(e.Exception);
                Console.WriteLine("  unhandled on the UI thread: " + e.Exception.GetBaseException().GetType().Name + ": " + e.Exception.GetBaseException().Message);
                e.Handled = true;
            };
            var exitCode = 1;
            dispatcher.BeginInvoke(new Action(async () =>
            {
                try
                {
                    exitCode = await harness.RunAsync(options["scenarios"].Split(','));
                }
                catch (Exception error)
                {
                    Console.WriteLine("harness stopped before it ran: " + error);
                }
                finally
                {
                    dispatcher.InvokeShutdown();
                }
            }));
            Dispatcher.Run();
            TerminateProcess(new IntPtr(-1), exitCode);
            return exitCode;
        }

        [DllImport("kernel32.dll")]
        static extern bool TerminateProcess(IntPtr process, int exitCode);
    }
}
