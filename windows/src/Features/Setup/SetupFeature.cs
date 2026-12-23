using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Net.Sockets;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace Duet
{
    enum UsbState { Unknown, ToolMissing, NotSeen, NeedsAllow, Ready }

    partial class Settings
    {
        public List<string> HandsFreePhones = new List<string>();
    }

    sealed class SetupFeature : Feature
    {
        static readonly string[] Appops =
        {
            "shell appops set " + Adb.AppPackage + " PROJECT_MEDIA allow",
            "shell appops set " + Adb.AppPackage + " SYSTEM_ALERT_WINDOW allow"
        };

        static readonly string[] Commands = Appops.Concat(new[] { "shell pm grant " + Adb.AppPackage + " android.permission.WRITE_SECURE_SETTINGS" }).ToArray();

        static readonly string[] Optional =
        {
            "shell appops set " + Adb.AppPackage + " REQUEST_INSTALL_PACKAGES allow",
            "shell cmd notification allow_dnd " + Adb.AppPackage,
            "shell appops set " + Adb.AppPackage + " MANAGE_EXTERNAL_STORAGE allow"
        };

        readonly DispatcherTimer usbWatch = new DispatcherTimer();
        TaskCompletionSource<int?> tlsPort;
        TaskCompletionSource<bool> confirmed;
        bool migrationTried;
        bool checkingUsb;
        int usbChecks;

        public SetupFeature(PhoneLink link) : base(link)
        {
            if (link.Settings.HandsFreePhones == null) link.Settings.HandsFreePhones = new List<string>();
            usbWatch.Tick += (s, e) =>
            {
                if (++usbChecks == 30) usbWatch.Interval = TimeSpan.FromSeconds(15);
                CheckUsb();
            };
            link.GrantsChanged += OnGrants;
            link.On("adb", message =>
            {
                var port = message.Int("tlsPort");
                tlsPort?.TrySetResult(port >= 1 && port <= 65535 ? port : null);
            });
            link.SessionClosed += () =>
            {
                migrationTried = false;
                tlsPort?.TrySetResult(null);
            };
        }

        public bool Running { get; private set; }
        public string Problem { get; private set; }
        public UsbState Usb { get; private set; }

        public override string Title => "Hands-free extras";
        public override string Glyph => "Sparkle";
        public override string Status => Link.OverAway ? LinkText.NeedsLocal : null;

        public override System.Windows.FrameworkElement CreateView() => new SetupView(Link, this);

        public void WatchUsb(bool watching)
        {
            if (!watching)
            {
                usbWatch.Stop();
                return;
            }
            usbChecks = 0;
            usbWatch.Interval = TimeSpan.FromSeconds(2);
            usbWatch.Start();
            CheckUsb();
        }

        async void CheckUsb()
        {
            if (checkingUsb || Link.Phone == null || Link.OverAway) return;
            checkingUsb = true;
            var model = Link.Phone.Model;
            UsbState state;
            try
            {
                var devices = await Task.Run(() => Adb.UsbDevices());
                state = Adb.PhoneSerials(devices, model).Length > 0 ? UsbState.Ready : devices.Any(device => device[1] == "unauthorized") ? UsbState.NeedsAllow : UsbState.NotSeen;
            }
            catch (Win32Exception)
            {
                state = UsbState.ToolMissing;
            }
            finally
            {
                checkingUsb = false;
            }
            if (state == Usb) return;
            Usb = state;
            Notify();
        }

        public static string Missing(PhoneGrants grants) => string.Join(", ", new[]
        {
            grants.ProjectMedia ? null : "screen capture without asking",
            grants.Overlay ? null : "starting from the background",
            grants.SecureSettings ? null : "turning on control by itself"
        }.Where(name => name != null));

        void OnGrants()
        {
            if (Link.OverAway) return;
            var grants = Link.Grants;
            var phone = Link.Phone;
            var remembered = Link.Settings.HandsFreePhones;
            if (grants.Complete) confirmed?.TrySetResult(true);
            if (grants.Complete && !remembered.Contains(phone.Id))
            {
                remembered.Add(phone.Id);
                Link.Settings.Save();
                ShowToast(PopupKind.Phone, "Hands-free extras are on", phone.Name + " can now start sharing and take control from this PC without a tap.");
            }
            else if (!grants.Complete && remembered.Remove(phone.Id))
            {
                Link.Settings.Save();
                ShowToast(PopupKind.Phone, "An update reset " + Missing(grants) + " on " + phone.Name, "Connect the phone with a USB cable and run Hands-free extras again on Duet's Phone page.");
            }
            if (grants.LegacyWireless && !(grants.ProjectMedia && grants.Overlay) && !migrationTried && Link.Route?.Kind == RouteKind.WiFi) Migrate();
            Notify();
        }

        static bool Grant(string serial, IEnumerable<string> commands) => commands.All(command => Adb.Run("-s " + serial + " " + command, 10000) == "");

        async void Migrate()
        {
            migrationTried = true;
            var host = Link.Route.Host;
            if (host.AddressFamily != AddressFamily.InterNetwork)
            {
                Log.Write("legacy migration: skipped, the phone is not reached over IPv4");
                return;
            }
            tlsPort = new TaskCompletionSource<int?>();
            Link.Send(Json.Message("enableWirelessDebugging"));
            try
            {
                var port = await Task.WhenAny(tlsPort.Task, Task.Delay(15000)) == tlsPort.Task ? tlsPort.Task.Result : null;
                var target = host + ":" + port;
                Log.Write("legacy migration: " + (port == null ? "the phone found no wireless debugging port"
                    : await Task.Run(() => Adb.Run("connect " + target, 10000).Contains("connected to") && Grant(target, Appops)) ? "granted over " + target : "could not grant over " + target));
                if (port != null) await Task.Run(() => Adb.Run("disconnect " + target, 5000));
            }
            catch (Win32Exception error)
            {
                Log.Write("legacy migration: " + Log.Describe(error));
            }
            finally
            {
                if (Link.IsConnected && !Link.OverAway)
                {
                    Link.Send(Json.Message("disableWirelessDebugging"));
                    Link.Send(Json.Message("checkGrants"));
                }
            }
        }

        public async void Run()
        {
            if (Running || Link.Phone == null || Link.OverAway) return;
            var phone = Link.Phone;
            Running = true;
            Problem = null;
            Notify();
            try
            {
                var serials = await Task.Run(() => Adb.PhoneSerials(Adb.UsbDevices(), phone.Model));
                if (serials.Length == 0) Problem = "Connect " + phone.Name + " to this PC with a USB cable, turn on USB debugging in Developer options and allow this PC on the phone, then try again.";
                else if (serials.Length > 1) Problem = "More than one " + phone.Model + " is connected. Unplug the others so Duet sets up " + phone.Name + ", then try again.";
                else if (Link.OverAway) Problem = LinkText.NeedsLocal;
                else if (!Link.IsConnected) Problem = "Open Duet on " + phone.Name + " so it's connected to this PC, then try again. Duet needs it to confirm the setup.";
                else if (!await Task.Run(() =>
                {
                    var granted = Grant(serials[0], Commands);
                    if (granted)
                        foreach (var command in Optional) Grant(serials[0], new[] { command });
                    return granted;
                })) Problem = "The phone refused a setup command. On Xiaomi phones, also turn on USB debugging (Security settings) in Developer options, then try again.";
                else
                {
                    confirmed = new TaskCompletionSource<bool>();
                    Link.Send(Json.Message("checkGrants"));
                    if (await Task.WhenAny(confirmed.Task, Task.Delay(10000)) != confirmed.Task)
                        Problem = "The setup ran on the phone on the cable, but " + phone.Name + " didn't confirm it. Check that the phone on the cable is " + phone.Name + ", then try again.";
                }
            }
            catch (Win32Exception error)
            {
                Log.Write("hands-free setup: " + Log.Describe(error));
                Problem = "Duet's setup tool is missing. Reinstall Duet.";
            }
            finally
            {
                confirmed = null;
                Running = false;
                Notify();
            }
        }    }
}
