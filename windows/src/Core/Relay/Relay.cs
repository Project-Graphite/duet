using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Duet
{
    sealed class RelayPlace
    {
        public string Host;
        public string Device;
        public string SealedKey;
        public string PhoneKey;
        public List<string> Forgotten = new List<string>();
    }

    partial class Settings
    {
        public RelayPlace Relay;
        public bool AwayDirect = true;
    }

    sealed class RelayPerson
    {
        public string Id;
        public string Name;
        public bool Owner;
        public long Used;
        public bool Online;
        public DateTime Seen;

        public static RelayPerson Read(Dictionary<string, object> person)
        {
            var devices = Json.List(person, "devices");
            return new RelayPerson
            {
                Id = person.Str("id"),
                Name = person.Str("name", 60),
                Owner = person.Bool("owner"),
                Used = person.Long("used"),
                Online = devices.Any(device => device.Bool("online")),
                Seen = DateTimeOffset.FromUnixTimeMilliseconds(devices.Select(device => device.Long("seen")).DefaultIfEmpty(0).Max()).LocalDateTime
            };
        }
    }

    sealed class Relay
    {
        readonly Settings settings;
        readonly Action<Action> onUi;
        readonly Action<RelaySocket> called;
        readonly Func<string> phoneName;
        readonly HashSet<string> devices = new HashSet<string>();
        RelayClient client;

        public Relay(Settings settings, Action<Action> onUi, Func<string> phoneName, Action<RelaySocket> called)
        {
            this.phoneName = phoneName;
            this.settings = settings;
            this.onUi = onUi;
            this.called = called;
        }

        public event Action Changed;

        public bool Joined => settings.Relay != null;
        public string Host => settings.Relay?.Host;
        public string Device => settings.Relay?.Device;
        public RelayState State { get; private set; }
        public bool Owner { get; private set; }
        public long Used { get; private set; }
        public long Limit { get; private set; }

        public async Task Join(RelayInvite invite)
        {
            if (invite.Host == Host && State != RelayState.Removed) throw new RelayRefused("already-joined");
            var sealedKey = RelayKey.CreateSealed();
            using (var key = RelayKey.Open(sealedKey))
            using (var line = await RelaySocket.Open(invite.Host, CancellationToken.None))
            {
                await line.Ask(Json.Message("join", "key", key.Public, "name", Environment.MachineName, "invite", invite.Code,
                    "proof", key.Prove(invite.Host, line.Nonce, "join", TlsChannel.Hex(TlsChannel.SHA256Hash(Encoding.UTF8.GetBytes(invite.Code))))), CancellationToken.None);
                Stop();
                Save(new RelayPlace { Host = invite.Host, Device = key.Device, SealedKey = sealedKey });
            }
        }

        public async Task Leave()
        {
            try
            {
                if (State == RelayState.Ready) await client.Ask("leave");
            }
            catch (IOException error)
            {
                Log.Write("leaving the relay: " + Log.Describe(error));
            }
            Stop();
            Save(null);
        }

        void Save(RelayPlace place)
        {
            settings.Relay = place;
            settings.Save();
        }

        public void Listen()
        {
            if (client != null || !Joined || State == RelayState.Removed) return;
            RelayKey key;
            try
            {
                key = RelayKey.Open(settings.Relay.SealedKey);
            }
            catch (CryptographicException error)
            {
                Log.Write("relay key cannot be unsealed: " + Log.Describe(error));
                State = RelayState.Removed;
                return;
            }
            RelayClient opened = null;
            opened = client = new RelayClient(Host, key, called, (state, ready) => onUi(() =>
            {
                if (client == opened) Update(state, ready);
            }));
        }

        public void Refresh() => client?.Refresh();

        public void Stop()
        {
            client?.Dispose();
            client = null;
            State = RelayState.Connecting;
            Owner = false;
            devices.Clear();
        }

        void Update(RelayState state, Dictionary<string, object> ready)
        {
            State = state;
            if (state == RelayState.Ready)
            {
                Owner = ready.Bool("owner");
                Used = ready.Long("used");
                Limit = ready.Long("limit");
                devices.Clear();
                devices.UnionWith(Json.List(ready, "devices").Select(device => device.Str("id")));
                foreach (var device in settings.Relay.Forgotten.ToArray()) RemoveDevice(device);
                AddPhone();
            }
            Changed?.Invoke();
        }

        public void Welcome(string key)
        {
            if (!Joined || PhoneKey == key) return;
            var device = DeviceOf(key);
            ForgetPhone();
            settings.Relay.PhoneKey = key;
            settings.Relay.Forgotten.Remove(device);
            settings.Save();
            Log.Write("the phone's relay key: " + device.Substring(0, 8));
            AddPhone();
        }

        string PhoneKey => settings.Relay?.PhoneKey;

        static string DeviceOf(string key) => TlsChannel.Hex(TlsChannel.SHA256Hash(Convert.FromBase64String(key)));

        async void AddPhone()
        {
            if (PhoneKey == null || State != RelayState.Ready || !devices.Add(DeviceOf(PhoneKey))) return;
            try
            {
                await client.Ask("addDevice", "key", PhoneKey, "name", phoneName());
            }
            catch (IOException error)
            {
                Log.Write("adding the phone to the relay: " + Log.Describe(error));
            }
        }

        public void ForgetPhone()
        {
            if (PhoneKey == null) return;
            var device = DeviceOf(PhoneKey);
            settings.Relay.PhoneKey = null;
            settings.Relay.Forgotten.Add(device);
            settings.Save();
            if (State == RelayState.Ready) RemoveDevice(device);
        }

        async void RemoveDevice(string device)
        {
            var place = settings.Relay;
            try
            {
                if (devices.Remove(device)) await client.Ask("removeDevice", "device", device);
                place.Forgotten.Remove(device);
                settings.Save();
            }
            catch (IOException error)
            {
                Log.Write("removing the phone from the relay: " + Log.Describe(error));
            }
        }

        async Task<Dictionary<string, object>> Ask(string type, params object[] fields) => await (client ?? throw new IOException("The relay is not connected")).Ask(type, fields);

        public async Task<RelayPerson[]> People()
        {
            var people = Json.List(await Ask("people"), "people").Select(RelayPerson.Read).ToArray();
            Used = people.First(person => person.Owner).Used;
            return people;
        }

        public async Task<string> Invite(string name) => (await Ask("invite", "name", name)).Str("link");

        public Task Remove(RelayPerson person) => Ask("removePerson", "person", person.Id);
    }
}
