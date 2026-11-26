using System.Collections.Generic;
using System.Threading.Tasks;

namespace Duet
{
    sealed class AdbState
    {
        public bool DeveloperOptions;
        public bool WirelessDebugging;
        public bool CanEnable;
        public int? TlsPort;
        public int? PairingPort;
    }

    sealed class WirelessDebugging
    {
        readonly PhoneLink link;
        TaskCompletionSource<bool> tlsPortWaiter;

        public WirelessDebugging(PhoneLink link)
        {
            this.link = link;
        }

        public AdbState State { get; } = new AdbState();

        public void Update(Dictionary<string, object> message)
        {
            State.WirelessDebugging = message.Bool("wirelessDebugging");
            State.CanEnable = message.Bool("canEnable");
            State.TlsPort = message.Int("tlsPort");
            State.PairingPort = message.Int("pairingPort");
            State.DeveloperOptions = message.Bool("developerOptions");
            if (State.TlsPort != null) tlsPortWaiter?.TrySetResult(true);
        }

        public async Task<bool> GrantAutoEnableAsync(string serial)
        {
            if (!await Task.Run(() => Engine.GrantSecureSettings(serial))) return false;
            link.Send(Json.Message("enableWirelessDebugging"));
            return true;
        }

        public Task<string> UsbSerialAsync()
        {
            var model = link.Phone.Model;
            return Task.Run(() => Engine.UsbSerial(model));
        }

        public async Task<string> ConnectWirelessAdbAsync()
        {
            if (link.Route == null) throw new StreamFailure("adb-unavailable", "The phone disconnected.");
            if (link.OverBluetooth) throw new StreamFailure("needs-wifi", "Screen mirroring needs Wi-Fi or a USB cable.");
            var host = link.Route.Host.ToString();
            if (!State.WirelessDebugging && State.CanEnable && State.TlsPort == null)
            {
                tlsPortWaiter = new TaskCompletionSource<bool>();
                link.Send(Json.Message("enableWirelessDebugging"));
                await Task.WhenAny(tlsPortWaiter.Task, Task.Delay(5000));
                if (link.Route == null) throw new StreamFailure("adb-unavailable", "The phone disconnected.");
            }
            var targets = new List<string>();
            if (State.TlsPort != null) targets.Add(host + ":" + State.TlsPort);
            targets.Add(host + ":5555");
            foreach (var target in targets)
            {
                var serial = await Task.Run(() => Engine.ConnectedSerial(target));
                if (serial != null) return serial;
            }
            foreach (var target in await Task.Run(() => Engine.MdnsTargets(host)))
            {
                var serial = await Task.Run(() => Engine.ConnectedSerial(target));
                if (serial != null) return serial;
            }
            if (State.WirelessDebugging || State.TlsPort != null) throw new StreamFailure("needs-adb-pairing", "This PC is not paired for wireless debugging yet.");
            throw new StreamFailure("adb-unavailable", "Turn on Wireless debugging in Developer options on your phone, then try again.");
        }
    }
}
