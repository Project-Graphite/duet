using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Windows.Devices.Bluetooth;
using Windows.Devices.Enumeration;
using Windows.Devices.Radios;
using Windows.Foundation.Metadata;
using Windows.Media.Audio;

namespace Duet
{
    enum BluetoothRadio { Missing, Off, On }

    sealed class BluetoothPhone
    {
        public string Name;
        public ulong Address;
        public Guid ContainerId;
    }

    sealed class BluetoothDevices
    {
        const string AddressProperty = "System.Devices.Aep.DeviceAddress";
        const string ContainerProperty = "System.Devices.Aep.ContainerId";
        const string MajorClassProperty = "System.Devices.Aep.Bluetooth.Cod.Major";

        readonly Action<Action> onUi;
        readonly Dictionary<string, BluetoothPhone> phones = new Dictionary<string, BluetoothPhone>();
        Radio radio;
        DeviceWatcher watcher;

        public BluetoothDevices(Action<Action> onUi)
        {
            this.onUi = onUi;
        }

        public BluetoothRadio State { get; private set; }
        public IEnumerable<BluetoothPhone> Phones => phones.Values;
        public event Action Changed;

        public static bool AudioSupported => ApiInformation.IsTypePresent("Windows.Media.Audio.AudioPlaybackConnection");

        public async void Start()
        {
            Radio found;
            try
            {
                var adapter = await BluetoothAdapter.GetDefaultAsync();
                found = adapter == null ? null : await adapter.GetRadioAsync();
            }
            catch (Exception error) when (error is COMException || error is UnauthorizedAccessException)
            {
                Log.Write("bluetooth radio unavailable: " + error.Message);
                return;
            }
            if (found == null) return;
            onUi(() =>
            {
                radio = found;
                radio.StateChanged += (s, e) => onUi(UpdateState);
                UpdateState();
                watcher = DeviceInformation.CreateWatcher(BluetoothDevice.GetDeviceSelectorFromPairingState(true), new[] { AddressProperty, ContainerProperty, MajorClassProperty }, DeviceInformationKind.AssociationEndpoint);
                watcher.Added += (s, device) => onUi(() =>
                {
                    if (!(device.Properties.TryGetValue(MajorClassProperty, out var major) && major is ushort majorClass && majorClass == 2
                        && device.Properties.TryGetValue(AddressProperty, out var address) && address is string text
                        && device.Properties.TryGetValue(ContainerProperty, out var container) && container is Guid containerId)) return;
                    phones[device.Id] = new BluetoothPhone { Name = device.Name, Address = Convert.ToUInt64(text.Replace(":", ""), 16), ContainerId = containerId };
                    Changed?.Invoke();
                });
                watcher.Updated += (s, update) => onUi(() =>
                {
                    if (phones.TryGetValue(update.Id, out var phone) && update.Properties.TryGetValue("System.ItemNameDisplay", out var name) && name is string text) phone.Name = text;
                });
                watcher.Removed += (s, update) => onUi(() => { if (phones.Remove(update.Id)) Changed?.Invoke(); });
                watcher.Start();
            });
        }

        void UpdateState()
        {
            State = radio.State == RadioState.On ? BluetoothRadio.On : BluetoothRadio.Off;
            Changed?.Invoke();
        }
    }

    sealed class BluetoothAudio : IDisposable
    {
        readonly AudioPlaybackConnection connection;

        public event Action StateChanged;

        BluetoothAudio(AudioPlaybackConnection connection)
        {
            this.connection = connection;
            connection.StateChanged += (s, e) => StateChanged?.Invoke();
        }

        public bool IsClosed => connection.State == AudioPlaybackConnectionState.Closed;

        public static async Task<BluetoothAudio> OpenAsync(BluetoothPhone phone)
        {
            AudioPlaybackConnection connection = null;
            try
            {
                var sources = await DeviceInformation.FindAllAsync(AudioPlaybackConnection.GetDeviceSelector(), new[] { "System.Devices.ContainerId" });
                var source = sources.FirstOrDefault(s => s.Properties.TryGetValue("System.Devices.ContainerId", out var container) && container is Guid id && id == phone.ContainerId);
                connection = source == null ? null : AudioPlaybackConnection.TryCreateFromId(source.Id);
                if (connection == null) throw new StreamFailure("bluetooth-unavailable", "Windows doesn't list " + phone.Name + " as an audio source. Remove it in Windows Bluetooth settings, pair it again, then try again.");
                var audio = new BluetoothAudio(connection);
                await connection.StartAsync();
                var opened = await connection.OpenAsync();
                if (opened.Status == AudioPlaybackConnectionOpenResultStatus.Success) return audio;
                Log.Write("bluetooth audio from " + phone.Name + ": " + opened.Status + " " + opened.ExtendedError?.Message);
                throw new StreamFailure("bluetooth-unavailable", phone.Name + " didn't send its audio. On the phone, open Bluetooth settings, open this PC's details and turn on Media audio, then try again.");
            }
            catch (Exception error) when (error is COMException || error is UnauthorizedAccessException)
            {
                connection?.Dispose();
                throw new StreamFailure("bluetooth-unavailable", "Windows couldn't start Bluetooth audio from " + phone.Name + ": " + error.Message);
            }
            catch
            {
                connection?.Dispose();
                throw;
            }
        }

        public void Dispose() => connection.Dispose();
    }
}
