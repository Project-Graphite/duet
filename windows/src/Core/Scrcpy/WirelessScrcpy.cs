using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;

namespace Duet
{
    sealed class WirelessScrcpy
    {
        readonly PhoneLink link;
        readonly Dictionary<object, ScrcpyProcess> windows = new Dictionary<object, ScrcpyProcess>();
        readonly Dictionary<object, Task> ending = new Dictionary<object, Task>();
        string request;
        string serial;
        bool requested;
        Task<string> opening;
        Task connecting = Task.CompletedTask;
        Task disconnecting = Task.CompletedTask;
        TaskCompletionSource<Dictionary<string, object>> reply;

        public WirelessScrcpy(PhoneLink link)
        {
            this.link = link;
            link.On("wirelessDebuggingState", message =>
            {
                if (request != null && message.Str("id") == request) reply?.TrySetResult(message);
            });
            link.LimitsChanged += () =>
            {
                if (requested && link.Route?.Kind == RouteKind.WiFi) link.Send(Json.Message("wirelessDebugging", "on", true, "id", request));
            };
        }

        public bool IsOwnedBy(object caller) => windows.ContainsKey(caller);
        public bool Busy => windows.Keys.Any(caller => caller is Feature);
        public int? ProcessId(object caller) => windows.TryGetValue(caller, out var engine) ? engine.ProcessId : null;

        public void Focus(object caller)
        {
            if (windows.TryGetValue(caller, out var engine)) engine.Focus();
        }

        public async Task<bool> Start(object caller, ScrcpyOptions options, Action<bool, string> exited)
        {
            if (IsOwnedBy(caller) || (caller is Feature && Busy)) throw new StreamFailure("busy", "Stop the other scrcpy session before starting this one.");
            var phone = link.Phone;
            var host = link.Route?.Host;
            if (!link.IsConnected || link.Route?.Kind != RouteKind.WiFi || host?.AddressFamily != AddressFamily.InterNetwork)
                throw new StreamFailure("needs-wifi", "scrcpy (Wi-Fi) needs an IPv4 Wi-Fi connection.");
            var engine = new ScrcpyProcess(link.OnUi);
            windows[caller] = engine;
            bool Wanted() => windows.TryGetValue(caller, out var current) && current == engine;
            try
            {
                if (ending.TryGetValue(caller, out var previous)) await previous;
                if (!Wanted()) return false;
                if (opening == null || opening.IsFaulted) opening = Open(phone, host);
                var target = await opening;
                if (!Wanted()) return false;

                engine.Launch(target, options, phone.Name, (failed, reason) =>
                {
                    if (!Wanted()) return;
                    Stop(caller);
                    exited(failed, reason);
                });
                return true;
            }
            catch (Win32Exception error)
            {
                if (!Wanted()) return false;
                Stop(caller);
                Log.Write("wireless scrcpy: " + Log.Describe(error));
                throw new StreamFailure("unavailable", error.NativeErrorCode == 2 || error.NativeErrorCode == 3 || error.NativeErrorCode == 267
                    ? "Duet's scrcpy engine is missing. Reinstall Duet." : "Windows couldn't start wireless scrcpy: " + error.Message);
            }
            catch (StreamFailure)
            {
                if (!Wanted()) return false;
                Stop(caller);
                throw;
            }
        }

        async Task<string> Open(PairedPhone phone, IPAddress host)
        {
            var id = Guid.NewGuid().ToString("N").Substring(0, 12);
            request = id;
            await disconnecting;
            if (request != id) return null;
            if (!link.IsConnected || link.Route?.Kind != RouteKind.WiFi || link.Phone != phone)
                throw new StreamFailure("needs-wifi", "Connect both devices to the same Wi-Fi network and try again.");

            var response = new TaskCompletionSource<Dictionary<string, object>>(TaskCreationOptions.RunContinuationsAsynchronously);
            reply = response;
            requested = link.Send(Json.Message("wirelessDebugging", "on", true, "id", id));
            if (!requested) throw new StreamFailure("unavailable", "The connection to " + phone.Name + " closed.");
            var answer = await Task.WhenAny(response.Task, Task.Delay(15000)) == response.Task ? response.Task.Result : null;
            if (request != id) return null;
            reply = null;
            if (answer == null) throw new StreamFailure("timeout", phone.Name + " didn't turn on wireless debugging in time.");
            if (!answer.Bool("on"))
            {
                requested = false;
                var reason = answer.Str("error") ?? "unavailable";
                throw new StreamFailure(reason, reason == "needs-extras" ? "Set up Hands-free extras once with a USB cable to use scrcpy (Wi-Fi)."
                    : reason == "needs-wifi" ? phone.Name + " must be connected over Wi-Fi to use scrcpy (Wi-Fi)."
                    : reason == "network-not-allowed" ? "On " + phone.Name + ", turn on Wireless debugging in Developer options once to allow this Wi-Fi network, then try again."
                    : phone.Name + " couldn't start wireless debugging.");
            }
            var port = answer.Int("port", 1024, 65535);
            if (!port.HasValue) throw new StreamFailure("unavailable", phone.Name + " reported an invalid wireless debugging port.");

            var target = host + ":" + port.Value;
            serial = target;
            var connect = Task.Run(() => Adb.Run("connect " + target, 10000));
            connecting = connect;
            var output = await connect;
            if (request != id) return null;
            if (Unauthorized(output)) throw NotAuthorized(phone.Name);
            var device = output.IndexOf("connected to", StringComparison.OrdinalIgnoreCase) >= 0
                ? await Task.Run(() => Adb.DeviceState(target)) : null;
            if (request != id) return null;
            if (device == "unauthorized") throw NotAuthorized(phone.Name);
            if (device != "device") throw new StreamFailure("unavailable", "Could not connect to " + phone.Name + " over wireless debugging.");
            return target;
        }

        public void Stop(object caller, bool sync = false)
        {
            if (!windows.TryGetValue(caller, out var engine)) return;
            windows.Remove(caller);
            engine.Kill();
            ending[caller] = engine.Stopped;
            if (windows.Count > 0) return;
            opening = null;
            reply?.TrySetResult(null);
            reply = null;
            if (requested) link.Send(Json.Message("wirelessDebugging", "on", false, "id", request));
            requested = false;
            request = null;
            if (serial == null) return;

            var target = serial;
            serial = null;
            var pending = connecting;
            Action disconnect = () =>
            {
                Task.WaitAny(new[] { pending }, sync ? 3000 : 12000);
                try { Adb.Run("disconnect " + target, 5000); }
                catch (Win32Exception error) { Log.Write("wireless scrcpy disconnect: " + Log.Describe(error)); }
            };
            if (sync) disconnect();
            else disconnecting = Task.Run(disconnect);
        }

        public static bool Unauthorized(string text) => text != null && (text.IndexOf("failed to authenticate", StringComparison.OrdinalIgnoreCase) >= 0
            || text.IndexOf("unauthorized", StringComparison.OrdinalIgnoreCase) >= 0);

        public static StreamFailure NotAuthorized(string name) => new StreamFailure("not-authorised", "Turn on USB debugging on " + name
            + ", connect the USB cable once and allow this PC, then try again.");
    }
}
