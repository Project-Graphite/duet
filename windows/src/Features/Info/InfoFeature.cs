using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Duet
{
    sealed class InfoFeature : Feature
    {
        readonly DispatcherTimer every = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        readonly Stopwatch clock = Stopwatch.StartNew();
        readonly PcStatusReader status = new PcStatusReader();
        PcStatus lastStatus;
        TimeSpan lastRead, lastInfo;

        [DllImport("kernel32.dll")]
        static extern ulong GetTickCount64();

        public InfoFeature(PhoneLink link) : base(link)
        {
            link.On("phoneInfo", message =>
            {
                Phone = message;
                Notify();
            });
            link.Connected += () =>
            {
                lastStatus = null;
                status.Reset();
                SendPcInfo();
                SendPcStatus(true);
                every.Start();
            };
            link.SessionClosed += Shutdown;
            link.Forgotten += () => Phone = null;
            link.DesktopStateChanged += (locked, sleeping) =>
            {
                if (!sleeping && lastStatus?.Locked != locked) SendPcStatus(true);
            };
            every.Tick += (s, e) =>
            {
                if (!Link.IsConnected) return;
                SendPcStatus(false);
                if (clock.Elapsed - lastInfo >= TimeSpan.FromMinutes(1)) SendPcInfo();
            };
        }

        public Dictionary<string, object> Phone { get; private set; }

        public string[] Wallpaper => Phone != null && Phone.TryGetValue("wallpaper", out var sent) && sent is object[] shades && shades.Length >= 1 && shades.Length <= 3 && shades.All(shade => shade is string text && Regex.IsMatch(text, "^#[0-9A-Fa-f]{6}$"))
            ? shades.Cast<string>().ToArray() : null;

        public override string Title => "Phone";
        public override string Glyph => "Phone";

        public override IEnumerable<PageSection> CreateSections()
        {
            yield return new PageSection("Device", new InfoView(Link, this, 0));
            yield return new PageSection("Battery and storage", new InfoView(Link, this, 1));
            yield return new PageSection("Display and network", new InfoView(Link, this, 2));
        }

        static string WindowsVersion()
        {
            using (var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion"))
            {
                var build = Convert.ToInt32(key?.GetValue("CurrentBuildNumber") ?? Environment.OSVersion.Version.Build);
                return (build >= 22000 ? "Windows 11" : "Windows 10") + " " + key?.GetValue("DisplayVersion") + " (build " + build + ")";
            }
        }

        void SendPcInfo()
        {
            lastInfo = clock.Elapsed;
            var message = Json.Message("pcInfo", "name", Environment.MachineName, "windows", WindowsVersion(), "uptimeSeconds", (long)(GetTickCount64() / 1000), "app", AppInfo.Version);
            var power = SystemInformation.PowerStatus;
            if (!power.BatteryChargeStatus.HasFlag(BatteryChargeStatus.NoSystemBattery) && !power.BatteryChargeStatus.HasFlag(BatteryChargeStatus.Unknown))
                message["battery"] = new Dictionary<string, object> { ["level"] = (int)Math.Round(power.BatteryLifePercent * 100), ["charging"] = power.PowerLineStatus == PowerLineStatus.Online };
            Link.Send(message);
        }

        void SendPcStatus(bool immediately)
        {
            if (!Link.IsConnected) return;
            var now = clock.Elapsed;
            if (!immediately && lastStatus != null && now - lastRead < TimeSpan.FromSeconds(10)) return;
            lastRead = now;
            var next = status.Read(Link.DesktopLocked);
            if (!immediately && lastStatus != null && !next.ChangedFrom(lastStatus)) return;
            if (!Link.Send(next.Message())) return;
            lastStatus = next;
        }

        public override void Shutdown()
        {
            every.Stop();
            status.Close();
        }
    }
}
