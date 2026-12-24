using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;
using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Net;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Duet
{
    interface IPcScreenService
    {
        bool Installed { get; }
        bool Enabled { get; }
        bool Available { get; }
        bool SetEnabled(bool on);
    }

    sealed class ServicePcScreenHost : IPcScreenHost, IPcScreenService
    {
        internal const string Prefix = "ProjectGraphite.Duet.";
        internal const string TestPrefix = Prefix + "Test.";
        const int Timeout = 1500;
        readonly IPcScreenHost local;
        readonly string prefix;
        readonly Func<uint> servicePid;
        readonly Func<bool> installed, enabled, inConsole;
        readonly Func<bool, bool> setEnabled;
        string phone;

        public bool Installed => installed();
        public bool Enabled => enabled();
        public bool Available => Enabled && servicePid() != 0 && inConsole();

        public static IPcScreenHost Windows(IPcScreenHost local)
        {
            if (NativeMedia.Headless) throw new InvalidOperationException("The desktop service is unavailable in headless mode.");
            var directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Duet");
            if (!string.Equals(directory, AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) return local;
            var executable = Path.Combine(directory, "DuetService.exe");
            return new ServicePcScreenHost(local, Prefix, RunningService, () => (uint)Process.GetCurrentProcess().SessionId == WTSGetActiveConsoleSessionId(),
                () => File.Exists(executable) && Machine(@"SYSTEM\CurrentControlSet\Services\DuetHost", key => true),
                () => Machine(@"SOFTWARE\ProjectGraphite\Duet", key => key.GetValue("LockScreenService") as int? == 1),
                on => Elevate(executable, directory, on));
        }

        internal static ServicePcScreenHost Headless(IPcScreenHost local, string prefix, Func<bool> enabled, Func<bool, bool> setEnabled,
            Func<bool> running, Func<bool> inConsole)
        {
            if (!NativeMedia.Headless || !prefix.StartsWith(TestPrefix, StringComparison.Ordinal))
                throw new InvalidOperationException("A headless desktop host needs its own pipe namespace.");
            return new ServicePcScreenHost(local, prefix, () => running() ? (uint)Process.GetCurrentProcess().Id : 0, inConsole, () => true, enabled, setEnabled);
        }

        ServicePcScreenHost(IPcScreenHost local, string prefix, Func<uint> servicePid, Func<bool> inConsole, Func<bool> installed,
            Func<bool> enabled, Func<bool, bool> setEnabled)
        {
            this.local = local;
            this.prefix = prefix;
            this.servicePid = servicePid;
            this.inConsole = inConsole;
            this.installed = installed;
            this.enabled = enabled;
            this.setEnabled = setEnabled;
        }

        public bool SetEnabled(bool on) => setEnabled(on);
        public PcScreenMonitor[] Monitors() => local.Monitors();
        public string DesktopError() => local.DesktopError();
        public byte[] Picture(PcScreenMonitor monitor, int side) => local.Picture(monitor, side);

        public IPcScreenInputSink Input() => Available ? new DesktopInput() : local.Input();

        public IDisposable ShowIndicator(string phone, Action stop)
        {
            this.phone = phone;
            return local.ShowIndicator(phone, stop);
        }

        public IPcScreenCapture Start(IPcScreenInputSink sink, PcScreenMonitor[] monitors, int width, int height, int fps, int bitrate,
            Func<PacketFlags, long, byte[], bool> packet, Action<string> ended)
        {
            if (!(sink is DesktopInput input)) return local.Start(sink, monitors, width, height, fps, bitrate, packet, ended);
            PipeStream control = null, commands = null, video = null;
            try
            {
                var service = servicePid();
                if (!Enabled || service == 0) return null;
                control = Open(prefix + "Host", PipeDirection.InOut, service);
                Complete(Send(control, new byte[] { 1 }));
                var response = Complete(Read(control, 36));
                var pid = BitConverter.ToUInt32(response, 0);
                var nonce = Encoding.ASCII.GetString(response, 4, 32);
                if (pid == 0 || !nonce.All(character => Uri.IsHexDigit(character))) throw new IOException("Invalid desktop host address.");
                var name = prefix + "Desktop." + Process.GetCurrentProcess().SessionId + "." + nonce;
                commands = Open(name, PipeDirection.InOut, pid);
                video = Open(name + ".Video", PipeDirection.In, pid);
                var capture = new Capture(control, commands, video, packet, ended);
                capture.Command(1, writer =>
                {
                    writer.Write(width);
                    writer.Write(height);
                    writer.Write(fps);
                    writer.Write(bitrate);
                    WriteFixed(writer, monitors[0].Id, 32);
                    WriteFixed(writer, phone ?? "", 64);
                    foreach (var monitor in monitors.Skip(1)) WriteFixed(writer, monitor.Id, 32);
                });
                input.Target = capture;
                control = commands = video = null;
                return capture;
            }
            catch (IOException error)
            {
                Log.Write("PC screen desktop host: " + Log.Describe(error));
                return null;
            }
            finally
            {
                video?.Dispose();
                commands?.Dispose();
                control?.Dispose();
            }
        }

        static bool Machine(string path, Func<RegistryKey, bool> check)
        {
            using (var machine = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
            using (var key = machine.OpenSubKey(path))
                return key != null && check(key);
        }

        static bool Elevate(string executable, string directory, bool on)
        {
            try
            {
                using (var process = Process.Start(new ProcessStartInfo(executable, on ? "--enable" : "--disable")
                {
                    UseShellExecute = true, Verb = "runas", WorkingDirectory = directory, WindowStyle = ProcessWindowStyle.Hidden
                }))
                {
                    process.WaitForExit();
                    return process.ExitCode == 0;
                }
            }
            catch (Win32Exception error)
            {
                if (error.NativeErrorCode != 1223) Log.Write("PC screen service: " + Log.Describe(error));
                return false;
            }
        }

        [DllImport("kernel32.dll")]
        static extern uint WTSGetActiveConsoleSessionId();

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr OpenSCManager(string machine, string database, uint access);

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr OpenService(IntPtr manager, string name, uint access);

        [DllImport("advapi32.dll", SetLastError = true)]
        static extern bool QueryServiceStatusEx(IntPtr service, int level, [Out] uint[] buffer, int size, out int needed);

        [DllImport("advapi32.dll")]
        static extern bool CloseServiceHandle(IntPtr handle);

        static uint RunningService()
        {
            var manager = OpenSCManager(null, null, 1);
            if (manager == IntPtr.Zero) return 0;
            try
            {
                var service = OpenService(manager, "DuetHost", 4);
                if (service == IntPtr.Zero) return 0;
                try
                {
                    var status = new uint[9];
                    return QueryServiceStatusEx(service, 0, status, status.Length * 4, out _) && status[1] == 4 ? status[7] : 0;
                }
                finally { CloseServiceHandle(service); }
            }
            finally { CloseServiceHandle(manager); }
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern SafePipeHandle CreateFile(string path, uint access, int sharing, IntPtr security,
            uint creation, uint flags, IntPtr template);

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool GetNamedPipeServerProcessId(SafePipeHandle pipe, out uint process);

        static PipeStream Open(string name, PipeDirection direction, uint pid)
        {
            if (NativeMedia.Headless != name.StartsWith(TestPrefix, StringComparison.Ordinal))
                throw new InvalidOperationException("A headless run reaches only test pipes, and a normal run never does.");
            var timeout = Stopwatch.StartNew();
            do
            {
                var handle = CreateFile(@"\\.\pipe\" + name, direction == PipeDirection.In ? 0x80000000u : 0x80000002u,
                    0, IntPtr.Zero, 3, 0x40110000, IntPtr.Zero);
                var error = Marshal.GetLastWin32Error();
                if (!handle.IsInvalid)
                {
                    if (GetNamedPipeServerProcessId(handle, out var server) && server == pid)
                        return new NamedPipeClientStream(direction, true, true, handle);
                    handle.Dispose();
                    throw new IOException("Unexpected desktop pipe server.");
                }
                handle.Dispose();
                if (error != 2 && error != 231) throw new IOException("Cannot open the desktop pipe.", new Win32Exception(error));
                Thread.Sleep(20);
            } while (timeout.ElapsedMilliseconds < Timeout);
            throw new IOException("The desktop pipe did not open.");
        }

        static async Task<byte[]> Read(PipeStream pipe, int size)
        {
            var data = new byte[size];
            for (var offset = 0; offset < data.Length;)
            {
                var read = await pipe.ReadAsync(data, offset, data.Length - offset).ConfigureAwait(false);
                if (read == 0) throw new EndOfStreamException();
                offset += read;
            }
            return data;
        }

        static async Task<bool> Send(PipeStream pipe, byte[] data)
        {
            await pipe.WriteAsync(data, 0, data.Length).ConfigureAwait(false);
            return true;
        }

        static T Complete<T>(Task<T> task)
        {
            if (Task.WhenAny(task, Task.Delay(Timeout)).GetAwaiter().GetResult() != task)
                throw new IOException("The desktop host did not respond.");
            return task.GetAwaiter().GetResult();
        }

        static void WriteFixed(BinaryWriter writer, string value, int length)
        {
            for (var i = 0; i < length; i++)
                writer.Write(i < value.Length && i < length - 1 ? (ushort)value[i] : (ushort)0);
        }

        sealed class DesktopInput : IPcScreenInputSink, IPcScreenSas
        {
            public volatile Capture Target;

            public string Check(PcScreenMonitor[] monitors) => null;
            public void Pointer(double x, double y, int button, bool? down, int dx, int dy) => Target?.Pointer(x, y, button, down, dx, dy);
            public void Key(ushort key, ushort[] modifiers) => Target?.Key(key, modifiers);
            public void Text(string text) => Target?.Text(text);
            public void Release() => Target?.Release();
            public void Sas() => Target?.Sas();
        }

        sealed class Capture : IPcScreenCapture
        {
            readonly PipeStream control, commands, video;
            readonly Func<PacketFlags, long, byte[], bool> packet;
            readonly Action<string> ended;
            string reason;
            int disposed;

            public Capture(PipeStream control, PipeStream commands, PipeStream video, Func<PacketFlags, long, byte[], bool> packet,
                Action<string> ended)
            {
                this.control = control;
                this.commands = commands;
                this.video = video;
                this.packet = packet;
                this.ended = ended;
                Task.Run(ReadVideo);
            }

            async Task ReadVideo()
            {
                try
                {
                    while (true)
                    {
                        var header = await Read(video, 13).ConfigureAwait(false);
                        var flags = (PacketFlags)header[0];
                        var pts = IPAddress.NetworkToHostOrder(BitConverter.ToInt64(header, 1));
                        var size = IPAddress.NetworkToHostOrder(BitConverter.ToInt32(header, 9));
                        if (size < 1 || size > StreamChannel.MaxPacket) throw new IOException("Invalid desktop packet size.");
                        var payload = await Read(video, size).ConfigureAwait(false);
                        if (flags == PacketFlags.End)
                        {
                            Fail(payload[0] == 1 ? "monitor-lost" : payload[0] == 2 ? "locked" : payload[0] == 3 ? "timeout" :
                                payload[0] == 4 ? "secure-desktop" : "unavailable");
                            return;
                        }
                        if (packet(flags, pts, payload)) KeyFrame();
                    }
                }
                catch (Exception error) when (error is IOException || error is ObjectDisposedException || error is InvalidOperationException)
                {
                    Fail("unavailable");
                }
            }

            void Fail(string error)
            {
                if (Volatile.Read(ref disposed) != 0 || Interlocked.CompareExchange(ref reason, error, null) != null) return;
                Log.Write("PC screen desktop host ended: " + error);
                ended(error);
            }

            void Write(PipeStream pipe, byte[] data)
            {
                lock (pipe)
                {
                    if (Volatile.Read(ref disposed) != 0 || reason != null) return;
                    try { Complete(Send(pipe, data)); }
                    catch (Exception error) when (error is IOException || error is ObjectDisposedException || error is InvalidOperationException)
                    {
                        Fail("unavailable");
                    }
                }
            }

            public void Command(byte type, Action<BinaryWriter> payload = null)
            {
                using (var data = new MemoryStream())
                using (var writer = new BinaryWriter(data))
                {
                    writer.Write(type);
                    writer.Write((ushort)0);
                    payload?.Invoke(writer);
                    var size = (ushort)(data.Length - 3);
                    data.Position = 1;
                    writer.Write(size);
                    Write(commands, data.ToArray());
                }
            }

            public void KeyFrame() => Command(6);
            public void LocalCursor(bool local) => Command(7, writer => writer.Write(local));
            public void Pointer(double x, double y, int button, bool? down, int dx, int dy) => Command(2, writer =>
            {
                writer.Write(x);
                writer.Write(y);
                writer.Write(button);
                writer.Write(down.HasValue ? down.Value ? 1 : 0 : -1);
                writer.Write(dx);
                writer.Write(dy);
            });
            public void Key(ushort key, ushort[] modifiers) => Command(3, writer =>
            {
                writer.Write(key);
                foreach (var modifier in modifiers) writer.Write(modifier);
            });
            public void Text(string text) => Command(4, writer =>
            {
                foreach (var character in text) writer.Write((ushort)character);
            });
            public void Release() => Command(5);
            public void Sas() => Write(control, new byte[] { 2 });

            public void Dispose()
            {
                if (Interlocked.Exchange(ref disposed, 1) != 0) return;
                commands.Dispose();
                video.Dispose();
                control.Dispose();
            }
        }
    }
}
