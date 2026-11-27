using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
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
                try
                {
                    if (EventWaitHandle.TryOpenExisting(QuitEventName, out var quit)) using (quit) quit.Set();
                }
                catch (UnauthorizedAccessException error)
                {
                    Environment.ExitCode = error.HResult;
                }
            }
            else if (args.Contains("--remove-per-user-install")) RemovePerUserInstall();
            else if (args.Contains("--start-at-sign-in")) StartupShortcut.Create();
            else RunApp(args.Contains("--background"));
        }

        static void RemovePerUserInstall()
        {
            var uninstaller = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Duet", "unins000.exe");
            if (!File.Exists(uninstaller)) return;
            var startAtSignIn = StartupShortcut.Exists;
            using (var uninstall = Process.Start(uninstaller, "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART"))
            {
                uninstall.WaitForExit();
                if (uninstall.ExitCode != 0) throw new InvalidOperationException(uninstaller + " exited with code " + uninstall.ExitCode);
            }
            if (startAtSignIn) StartupShortcut.Create();
        }

        static void RunApp(bool background)
        {
            using (var single = new Mutex(true, AppMutexName, out var first, ReachableByAdministrators(new MutexSecurity(), (int)MutexRights.Synchronize)))
            {
                if (!first)
                {
                    AllowSetForegroundWindow(-1);
                    if (EventWaitHandle.TryOpenExisting(ShowEventName, out var show)) using (show) show.Set();
                    return;
                }
                var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                app.DispatcherUnhandledException += (s, e) => Log.Write("unhandled: " + Log.Describe(e.Exception) + " at " + (e.Exception.GetBaseException().StackTrace ?? "").Replace("\r", "").Replace("\n", " | "));
                var link = new PhoneLink(app.Dispatcher);
                var features = new Features(link);
                MainWindow window = null;
                Action open = () =>
                {
                    link.ResetBluetoothBackoff();
                    if (window == null)
                    {
                        window = new MainWindow(link, features);
                        window.Closed += (s, e) => window = null;
                    }
                    window.Show();
                    if (window.WindowState == WindowState.Minimized) window.WindowState = WindowState.Normal;
                    window.Activate();
                };
                Action quit = () =>
                {
                    link.Shutdown();
                    app.Shutdown();
                };
                using (var tray = new Tray(link, features, open, quit))
                {
                    WatchSignal(new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName), () => app.Dispatcher.BeginInvoke(open));
                    WatchSignal(new EventWaitHandle(false, EventResetMode.AutoReset, QuitEventName, out _,
                        ReachableByAdministrators(new EventWaitHandleSecurity(), (int)(EventWaitHandleRights.Modify | EventWaitHandleRights.Synchronize))), () => app.Dispatcher.BeginInvoke(quit));
                    link.Start();
                    if (!background) app.Dispatcher.BeginInvoke(open);
                    app.Run();
                }
            }
        }

        static T ReachableByAdministrators<T>(T security, int administratorRights) where T : ObjectSecurity
        {
            security.SetSecurityDescriptorSddlForm("D:(A;;GA;;;" + WindowsIdentity.GetCurrent().User.Value + ")(A;;0x" + administratorRights.ToString("X") + ";;;BA)");
            return security;
        }

        [DllImport("user32.dll")]
        static extern bool AllowSetForegroundWindow(int processId);

        static void WatchSignal(EventWaitHandle signal, Action onSignal)
        {
            new Thread(() => { while (true) { signal.WaitOne(); onSignal(); } }) { IsBackground = true, Name = "signal" }.Start();
        }
    }
}
