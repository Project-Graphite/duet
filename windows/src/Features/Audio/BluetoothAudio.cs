using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Windows.Devices.Enumeration;
using Windows.Foundation.Metadata;
using Windows.Media.Audio;

namespace Duet
{
    sealed class BluetoothAudio : IDisposable
    {
        readonly AudioPlaybackConnection connection;

        public event Action StateChanged;

        BluetoothAudio(AudioPlaybackConnection connection)
        {
            this.connection = connection;
            connection.StateChanged += (s, e) => StateChanged?.Invoke();
        }

        public static bool Supported => ApiInformation.IsTypePresent("Windows.Media.Audio.AudioPlaybackConnection");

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
                Log.Write("bluetooth audio from " + phone.Name + ": " + opened.Status + " " + (opened.ExtendedError == null ? "" : " 0x" + opened.ExtendedError.HResult.ToString("X8")));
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
