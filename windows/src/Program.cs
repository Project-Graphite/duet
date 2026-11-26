using System;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;

namespace Duet
{
    static class Program
    {
        const string AppMutexName = "Duet.App";
        const string QuitEventName = "Duet.Quit";
        const string ShowEventName = "Duet.Show";

        [STAThread]
        static void Main(string[] args)
        {
            if (args.Contains("--quit"))
            {
                if (EventWaitHandle.TryOpenExisting(QuitEventName, out var quit)) using (quit) quit.Set();
            }
            else RunApp(args.Contains("--background"));
        }

        public static string ExePath => Process.GetCurrentProcess().MainModule.FileName;

        public static string Version => System.Reflection.Assembly.GetExecutingAssembly().GetName().Version.ToString(3);

        public const string ReleasesUrl = "https://github.com/Project-Graphite/duet/releases/latest";

        static void RunApp(bool background)
        {
            using (var single = new Mutex(true, AppMutexName, out var first))
            {
                if (!first)
                {
                    AllowSetForegroundWindow(-1);
                    if (EventWaitHandle.TryOpenExisting(ShowEventName, out var show)) using (show) show.Set();
                    return;
                }
                var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                app.DispatcherUnhandledException += (s, e) => Log.Write("unhandled: " + e.Exception);
                var controller = new PhoneController(app.Dispatcher);
                MainWindow window = null;
                Action open = () =>
                {
                    controller.ResetBluetoothBackoff();
                    if (window == null)
                    {
                        window = new MainWindow(controller);
                        window.Closed += (s, e) => window = null;
                    }
                    window.Show();
                    if (window.WindowState == WindowState.Minimized) window.WindowState = WindowState.Normal;
                    window.Activate();
                };
                Action quit = () =>
                {
                    controller.Shutdown();
                    app.Shutdown();
                };
                using (var tray = new Tray(controller, open, quit))
                {
                    controller.NeedsStreamingSetup += () => { open(); window.ShowStreamingSetup(); };
                    WatchSignal(new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName), () => app.Dispatcher.BeginInvoke(open));
                    WatchSignal(new EventWaitHandle(false, EventResetMode.AutoReset, QuitEventName), () => app.Dispatcher.BeginInvoke(quit));
                    controller.Start();
                    if (!background) app.Dispatcher.BeginInvoke(open);
                    app.Run();
                }
            }
        }

        [DllImport("user32.dll")]
        static extern bool AllowSetForegroundWindow(int processId);

        static void WatchSignal(EventWaitHandle signal, Action onSignal)
        {
            new Thread(() => { while (true) { signal.WaitOne(); onSignal(); } }) { IsBackground = true, Name = "signal" }.Start();
        }
    }
}
