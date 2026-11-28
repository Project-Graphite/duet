using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Duet
{
    sealed class InfoFeature : Feature
    {
        readonly DispatcherTimer every = new DispatcherTimer { Interval = TimeSpan.FromMinutes(1) };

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
                SendPcInfo();
                every.Start();
            };
            link.SessionClosed += every.Stop;
            link.Forgotten += () => Phone = null;
            every.Tick += (s, e) => SendPcInfo();
        }

        public Dictionary<string, object> Phone { get; private set; }

        public override string Title => "Phone";
        public override string Glyph => "Phone";

        public override System.Windows.FrameworkElement CreateView() => new InfoView(Link, this);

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
            var message = Json.Message("pcInfo", "name", Environment.MachineName, "windows", WindowsVersion(), "uptimeSeconds", (long)(GetTickCount64() / 1000), "app", AppInfo.Version);
            var power = SystemInformation.PowerStatus;
            if (!power.BatteryChargeStatus.HasFlag(BatteryChargeStatus.NoSystemBattery) && !power.BatteryChargeStatus.HasFlag(BatteryChargeStatus.Unknown))
                message["battery"] = new Dictionary<string, object> { ["level"] = (int)Math.Round(power.BatteryLifePercent * 100), ["charging"] = power.PowerLineStatus == PowerLineStatus.Online };
            Link.Send(message);
        }

        public override void Shutdown() => every.Stop();
    }
}