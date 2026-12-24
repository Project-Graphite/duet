using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Threading;
using System.Windows;
using System.Windows.Shell;

namespace Duet
{
    static class Program
    {
        const string AppMutexName = "Duet.App";
        const string QuitEventName = "Duet.Quit";
        const string ShowEventName = "Duet.Show";
        const string QuickEventName = "Duet.Quick.";

        [STAThread]
        static void Main(string[] args)
        {
            var invite = args.Where(arg => arg.StartsWith("duet:", StringComparison.OrdinalIgnoreCase)).Take(1).ToArray();
            if (invite.Length > 0) RunApp(false, null, Inbox.Invite, invite);
            else if (args.Contains("--quit"))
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
            else if (args.Contains("--add-send-to")) SendToShortcut.Create();
            else
            {
                var sent = args.SkipWhile(arg => arg != "--send").Skip(1).Select(Path.GetFullPath).ToArray();
                RunApp(args.Contains("--background") || sent.Length > 0, args.SkipWhile(arg => arg != "--quick").Skip(1).FirstOrDefault(), Inbox.Send, sent);
            }
        }

        static void RemovePerUserInstall()
        {
            var uninstaller = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Duet", "unins000.exe");
            if (!File.Exists(uninstaller)) return;
            var startAtSignIn = StartupShortcut.Exists;
            try
            {
                using (var uninstall = Process.Start(uninstaller, "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART"))
                {
                    if (!uninstall.WaitForExit(120000))
                    {
                        Log.Write("removing the per-user install: timed out, stopping it");
                        Environment.ExitCode = 1;
                        try
                        {
                            uninstall.Kill();
                            uninstall.WaitForExit(10000);
                        }
                        catch (InvalidOperationException)
                        {
                            Log.Write("removing the per-user install: it finished while being stopped");
                        }
                    }
                    else if (uninstall.ExitCode != 0)
                    {
                        Log.Write("removing the per-user install: exit code " + uninstall.ExitCode);
                        Environment.ExitCode = 1;
                    }
                }
            }
            catch (Win32Exception error)
            {
                Log.Write("removing the per-user install: " + Log.Describe(error));
                Environment.ExitCode = 1;
            }
            if (startAtSignIn) StartupShortcut.Create();
        }

        static void LogCrash(Exception error) => Log.Write("unhandled: " + (error == null ? "unknown" : Log.Describe(error) + " at " + (error.GetBaseException().StackTrace ?? "").Replace("\r", "").Replace("\n", " | ")));

        static void RunApp(bool background, string quick, Inbox inbox, string[] handed)
        {
            using (var single = new Mutex(true, AppMutexName, out var first, ReachableByAdministrators(new MutexSecurity(), (int)MutexRights.Synchronize)))
            {
                if (!first)
                {
                    AllowSetForegroundWindow(-1);
                    if (handed.Length > 0) inbox.Queue(handed);
                    if (EventWaitHandle.TryOpenExisting(handed.Length > 0 ? inbox.SignalName : quick == null ? ShowEventName : QuickEventName + quick, out var signal)) using (signal) signal.Set();
                    return;
                }
                Toasts.Identify();
                var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                Toasts.Start(app.Dispatcher);
                RegisterApplicationRestart("--background", 0);
                app.DispatcherUnhandledException += (s, e) =>
                {
                    LogCrash(e.Exception);
                    e.Handled = !(e.Exception is OutOfMemoryException || e.Exception is AccessViolationException);
                };
                AppDomain.CurrentDomain.UnhandledException += (s, e) => LogCrash(e.ExceptionObject as Exception);
                DiskCache.RemoveAbandonedPreviews();
                var link = new PhoneLink(app.Dispatcher);
                app.SessionEnding += (s, e) => link.Shutdown();
                Design.Use(link.Settings.Theme ?? "dark");
                Design.UseInterfaceSize(link.Settings.InterfaceSize);
                var features = new Features(link);
                MainWindow window = null;
                Action open = () =>
                {
                    link.ResetBackoff();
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
                var signals = new Signals();
                using (var tray = new Tray(link, features, open, quit))
                {
                    signals.Watch(new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName), () => app.Dispatcher.BeginInvoke(open));
                    signals.Watch(new EventWaitHandle(false, EventResetMode.AutoReset, QuitEventName, out _,
                        ReachableByAdministrators(new EventWaitHandleSecurity(), (int)(EventWaitHandleRights.Modify | EventWaitHandleRights.Synchronize))), () => app.Dispatcher.BeginInvoke(quit));
                    var sendToPhone = new SendToPhone(link, features, open);
                    signals.Watch(new EventWaitHandle(false, EventResetMode.AutoReset, Inbox.Send.SignalName), () => app.Dispatcher.BeginInvoke(new Action(sendToPhone.Arrived)));
                    Action invited = () =>
                    {
                        if (!(Inbox.Invite.Take().LastOrDefault() is string offered)) return;
                        open();
                        window.OfferInvite(offered);
                    };
                    signals.Watch(new EventWaitHandle(false, EventResetMode.AutoReset, Inbox.Invite.SignalName), () => app.Dispatcher.BeginInvoke(invited));
                    if (handed.Length > 0) inbox.Queue(handed);
                    app.Dispatcher.BeginInvoke(new Action(sendToPhone.Arrived));
                    app.Dispatcher.BeginInvoke(invited);
                    foreach (var feature in features.All)
                    {
                        signals.Watch(new EventWaitHandle(false, EventResetMode.AutoReset, QuickEventName + feature.Id), () => app.Dispatcher.BeginInvoke(new Action(() =>
                        {
                            if (!feature.Included) return;
                            if (feature.Quick != null) feature.Quick.Run();
                            else
                            {
                                open();
                                feature.RequestOpen();
                            }
                        })));
                    }
                    string listed = null;
                    Action list = () =>
                    {
                        var shown = features.Included.Where(feature => feature.Quick != null).ToArray();
                        var labels = string.Join(",", shown.Select(feature => feature.Id + feature.Quick.Label));
                        if (labels == listed) return;
                        listed = labels;
                        var jumpList = new JumpList();
                        foreach (var feature in shown) jumpList.JumpItems.Add(new JumpTask { Title = feature.Quick.Label, Arguments = "--quick " + feature.Id, ApplicationPath = Assembly.GetExecutingAssembly().Location, IconResourcePath = Assembly.GetExecutingAssembly().Location });
                        JumpList.SetJumpList(app, jumpList);
                        jumpList.Apply();
                    };
                    list();
                    features.Hotkeys.Start();
                    link.Changed += list;
                    foreach (var feature in features.All) feature.Changed += list;
                    signals.Start();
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

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        static extern int RegisterApplicationRestart(string commandLine, int flags);

        sealed class Signals
        {
            readonly List<KeyValuePair<WaitHandle, Action>> watched = new List<KeyValuePair<WaitHandle, Action>>();

            public void Watch(EventWaitHandle signal, Action onSignal) => watched.Add(new KeyValuePair<WaitHandle, Action>(signal, onSignal));

            public void Start()
            {
                var handles = watched.Select(entry => entry.Key).ToArray();
                new Thread(() => { while (true) watched[WaitHandle.WaitAny(handles)].Value(); }) { IsBackground = true, Name = "signal" }.Start();
            }
        }
    }
}
