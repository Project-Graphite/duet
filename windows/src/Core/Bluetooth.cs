using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Windows.Devices.Bluetooth;
using Windows.Devices.Enumeration;
using Windows.Devices.Radios;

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
                Log.Write("bluetooth radio unavailable: " + Log.Describe(error));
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
}
