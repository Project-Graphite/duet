using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Net.Sockets;
using System.Threading.Tasks;

namespace Duet
{
    sealed class WirelessScrcpy
    {
        readonly PhoneLink link;
        readonly ScrcpyProcess engine;
        object owner;
        string request;
        string serial;
        bool requested;
        Task connecting = Task.CompletedTask;
        Task disconnecting = Task.CompletedTask;
        TaskCompletionSource<Dictionary<string, object>> reply;

        public WirelessScrcpy(PhoneLink link)
        {
            this.link = link;
            engine = new ScrcpyProcess(link.OnUi);
            link.On("wirelessDebuggingState", message =>
            {
                if (request != null && message.Str("id") == request) reply?.TrySetResult(message);
            });
        }

        public bool IsOwnedBy(object caller) => owner == caller;
        public bool Busy => owner != null;
        public int? ProcessId => engine.ProcessId;

        public async Task<bool> Start(object caller, ScrcpyOptions options, Action<bool, string> exited)
        {
            if (Busy) throw new StreamFailure("busy", "Stop the other scrcpy session before starting this one.");
            var phone = link.Phone;
            var host = link.Route?.Host;
            if (!link.IsConnected || link.Route?.Kind != RouteKind.WiFi || host?.AddressFamily != AddressFamily.InterNetwork)
                throw new StreamFailure("needs-wifi", "scrcpy (Wi-Fi) needs an IPv4 Wi-Fi connection.");
            var id = Guid.NewGuid().ToString("N").Substring(0, 12);
            owner = caller;
            request = id;
            try
            {
                await engine.Stopped;
                await disconnecting;
                if (request != id) return false;
                if (!link.IsConnected || link.Route?.Kind != RouteKind.WiFi || link.Phone != phone)
                    throw new StreamFailure("needs-wifi", "Connect both devices to the same Wi-Fi network and try again.");

                var response = new TaskCompletionSource<Dictionary<string, object>>(TaskCreationOptions.RunContinuationsAsynchronously);
                reply = response;
                requested = link.Send(Json.Message("wirelessDebugging", "on", true, "id", id));
                if (!requested) throw new StreamFailure("unavailable", "The connection to " + phone.Name + " closed.");
                var answer = await Task.WhenAny(response.Task, Task.Delay(15000)) == response.Task ? response.Task.Result : null;
                if (request != id) return false;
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
                var opening = Task.Run(() => Adb.Run("connect " + target, 10000));
                connecting = opening;
                var output = await opening;
                if (request != id) return false;
                if (Unauthorized(output)) throw NotAuthorized(phone.Name);
                var device = output.IndexOf("connected to", StringComparison.OrdinalIgnoreCase) >= 0
                    ? await Task.Run(() => Adb.DeviceState(target)) : null;
                if (request != id) return false;
                if (device == "unauthorized") throw NotAuthorized(phone.Name);
                if (device != "device") throw new StreamFailure("unavailable", "Could not connect to " + phone.Name + " over wireless debugging.");

                engine.Launch(target, options, phone.Name, (failed, reason) =>
                {
                    if (request != id) return;
                    Stop(caller);
                    exited(failed, reason);
                });
                return true;
            }
            catch (Win32Exception error)
            {
                if (request != id) return false;
                Stop(caller);
                Log.Write("wireless scrcpy: " + Log.Describe(error));
                throw new StreamFailure("unavailable", error.NativeErrorCode == 2 || error.NativeErrorCode == 3 || error.NativeErrorCode == 267
                    ? "Duet's scrcpy engine is missing. Reinstall Duet." : "Windows couldn't start wireless scrcpy: " + error.Message);
            }
            catch (StreamFailure)
            {
                Stop(caller);
                throw;
            }
        }

        public void Stop(object caller, bool sync = false)
        {
            if (!IsOwnedBy(caller)) return;
            owner = null;
            reply?.TrySetResult(null);
            reply = null;
            engine.Kill();
            if (requested) link.Send(Json.Message("wirelessDebugging", "on", false, "id", request));
            requested = false;
            request = null;
            if (serial == null) return;

            var target = serial;
            serial = null;
            var opening = connecting;
            Action disconnect = () =>
            {
                Task.WaitAny(new[] { opening }, sync ? 3000 : 12000);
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
