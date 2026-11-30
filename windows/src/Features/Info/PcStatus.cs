using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Duet
{
    sealed class PcStatus
    {
        public bool Locked;
        public uint IdleSeconds;
        public int Cpu;
        public long MemoryUsed, MemoryTotal, DiskFree, DiskTotal;
        public int? Battery;
        public bool Charging;
        public string Network;

        public bool ChangedFrom(PcStatus last) =>
            Locked != last.Locked || IdleSeconds / 60 != last.IdleSeconds / 60 ||
            Math.Abs(Cpu - last.Cpu) >= 5 ||
            MemoryTotal != last.MemoryTotal || Math.Abs(MemoryUsed - last.MemoryUsed) >= Math.Max(1, MemoryTotal / 20) ||
            DiskTotal != last.DiskTotal || Math.Abs(DiskFree - last.DiskFree) >= (1L << 30) ||
            Battery != last.Battery || Charging != last.Charging || Network != last.Network;

        public Dictionary<string, object> Message()
        {
            var message = Json.Message("pcStatus", "locked", Locked, "idleSeconds", IdleSeconds, "cpu", Cpu,
                "memoryUsed", MemoryUsed, "memoryTotal", MemoryTotal, "diskFree", DiskFree, "diskTotal", DiskTotal, "network", Network);
            if (Battery.HasValue) message["battery"] = new Dictionary<string, object> { ["level"] = Battery.Value, ["charging"] = Charging };
            return message;
        }
    }

    sealed class PcStatusReader
    {
        readonly string systemDrive = Path.GetPathRoot(Environment.SystemDirectory);
        long previousIdle, previousTotal;
        int cpu;
        IntPtr cpuQuery, cpuCounter;
        bool multipleProcessorGroups;

        [StructLayout(LayoutKind.Sequential)]
        struct MemoryStatus
        {
            public uint Length, Load;
            public long TotalPhysical, AvailablePhysical, TotalPageFile, AvailablePageFile, TotalVirtual, AvailableVirtual, AvailableExtendedVirtual;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct LastInput
        {
            public uint Size, Tick;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct CounterValue
        {
            public uint Status;
            public double Value;
        }

        [DllImport("kernel32.dll")]
        static extern bool GetSystemTimes(out long idle, out long kernel, out long user);

        [DllImport("kernel32.dll")]
        static extern ushort GetActiveProcessorGroupCount();

        [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
        static extern uint PdhOpenQuery(string source, IntPtr userData, out IntPtr query);

        [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
        static extern uint PdhAddEnglishCounter(IntPtr query, string path, IntPtr userData, out IntPtr counter);

        [DllImport("pdh.dll")]
        static extern uint PdhCollectQueryData(IntPtr query);

        [DllImport("pdh.dll")]
        static extern uint PdhGetFormattedCounterValue(IntPtr counter, uint format, IntPtr type, out CounterValue value);

        [DllImport("pdh.dll")]
        static extern uint PdhCloseQuery(IntPtr query);

        [DllImport("kernel32.dll")]
        static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        static extern bool GetDiskFreeSpaceEx(string directory, out long available, out long total, out long free);

        [DllImport("user32.dll")]
        static extern bool GetLastInputInfo(ref LastInput info);

        public void Reset()
        {
            Close();
            previousIdle = previousTotal = 0;
            cpu = 0;
            multipleProcessorGroups = GetActiveProcessorGroupCount() > 1;
            if (!multipleProcessorGroups || PdhOpenQuery(null, IntPtr.Zero, out cpuQuery) != 0) return;
            if (PdhAddEnglishCounter(cpuQuery, @"\Processor Information(_Total)\% Processor Time", IntPtr.Zero, out cpuCounter) != 0)
                Close();
        }

        public void Close()
        {
            if (cpuQuery != IntPtr.Zero) PdhCloseQuery(cpuQuery);
            cpuQuery = cpuCounter = IntPtr.Zero;
        }

        public PcStatus Read(bool locked)
        {
            var status = new PcStatus { Locked = locked, Cpu = ReadCpu(), Network = Network() };
            var input = new LastInput { Size = (uint)Marshal.SizeOf(typeof(LastInput)) };
            if (GetLastInputInfo(ref input))
                status.IdleSeconds = unchecked((uint)Environment.TickCount - input.Tick) / 1000;
            var memory = new MemoryStatus { Length = (uint)Marshal.SizeOf(typeof(MemoryStatus)) };
            if (GlobalMemoryStatusEx(ref memory))
            {
                status.MemoryUsed = Math.Max(0, Math.Min(memory.TotalPhysical, memory.TotalPhysical - memory.AvailablePhysical));
                status.MemoryTotal = memory.TotalPhysical;
            }
            if (GetDiskFreeSpaceEx(systemDrive, out var availableBytes, out var totalBytes, out _))
            {
                status.DiskFree = Math.Min(availableBytes, totalBytes);
                status.DiskTotal = totalBytes;
            }
            var power = SystemInformation.PowerStatus;
            var battery = power.BatteryChargeStatus;
            if (battery != BatteryChargeStatus.Unknown && !battery.HasFlag(BatteryChargeStatus.NoSystemBattery))
            {
                status.Battery = (int)Math.Round(power.BatteryLifePercent * 100);
                status.Charging = battery.HasFlag(BatteryChargeStatus.Charging);
            }
            return status;
        }

        int ReadCpu()
        {
            if (multipleProcessorGroups)
            {
                if (cpuCounter != IntPtr.Zero && PdhCollectQueryData(cpuQuery) == 0 &&
                    PdhGetFormattedCounterValue(cpuCounter, 0x200, IntPtr.Zero, out var value) == 0 && value.Status <= 1 && !double.IsNaN(value.Value) && !double.IsInfinity(value.Value))
                    cpu = (int)Math.Max(0, Math.Min(100, Math.Round(value.Value)));
            }
            else if (GetSystemTimes(out var idle, out var kernel, out var user))
            {
                var total = kernel + user;
                var elapsed = total - previousTotal;
                if (elapsed > 0) cpu = (int)Math.Max(0, Math.Min(100, Math.Round(100 * (1 - (double)(idle - previousIdle) / elapsed))));
                previousIdle = idle;
                previousTotal = total;
            }
            return cpu;
        }

        static string Network()
        {
            try
            {
                var connected = NetworkInterface.GetAllNetworkInterfaces()
                    .Where(adapter => adapter.OperationalStatus == OperationalStatus.Up && (IsEthernet(adapter.NetworkInterfaceType) || adapter.NetworkInterfaceType == NetworkInterfaceType.Wireless80211) &&
                        adapter.GetIPProperties().GatewayAddresses.Any(gateway => !gateway.Address.Equals(IPAddress.Any) && !gateway.Address.Equals(IPAddress.IPv6Any)))
                    .OrderByDescending(adapter => IsEthernet(adapter.NetworkInterfaceType))
                    .FirstOrDefault();
                return connected == null ? "none" : IsEthernet(connected.NetworkInterfaceType) ? "ethernet" : "wifi";
            }
            catch (NetworkInformationException)
            {
                return "none";
            }
        }

        static bool IsEthernet(NetworkInterfaceType type) =>
            type == NetworkInterfaceType.Ethernet || type == NetworkInterfaceType.GigabitEthernet ||
            type == NetworkInterfaceType.FastEthernetFx || type == NetworkInterfaceType.FastEthernetT ||
            type == NetworkInterfaceType.Ethernet3Megabit;
    }
}
