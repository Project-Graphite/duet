using System;
using System.Collections.Generic;
using System.Windows.Threading;

namespace Duet
{
    sealed class StatusFeature : Feature
    {
        public static readonly string[] DndModes = { "off", "priority", "alarms", "silent" };

        readonly DispatcherTimer patience = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };

        public StatusFeature(PhoneLink link) : base(link)
        {
            link.On("phoneStatus", message =>
            {
                Battery = message.Int("battery", 0, 100);
                Charging = message.Bool("charging");
                Wifi = message.Int("wifi", 0, 4) ?? 0;
                Signal = message.Int("signal", 0, 4) ?? 0;
                Network = message.Str("network", 20);
                Bluetooth = message.Bool("bluetooth");
                Reported = true;
                Notify();
            });
            link.Connected += () =>
            {
                patience.Stop();
                patience.Start();
            };
            patience.Tick += (s, e) =>
            {
                patience.Stop();
                Notify();
            };
            link.SessionClosed += () =>
            {
                Reported = false;
                Network = null;
                Notify();
            };
            Dnd = link.SharePhone("phone.dnd", value => value is string mode && Array.IndexOf(DndModes, mode) >= 0);
        }

        public SharedSetting Dnd { get; }
        public int? Battery { get; private set; }
        public bool Charging { get; private set; }
        public int Wifi { get; private set; }
        public int Signal { get; private set; }
        public string Network { get; private set; }
        public bool Bluetooth { get; private set; }
        public bool Reported { get; private set; }

        public bool AwaitingStatus => Link.IsConnected && !Reported && patience.IsEnabled;

        public override string Glyph => "Phone";

        public override string WidgetTitle => "Status";

        public override string WidgetSize => "wide";

        public override System.Windows.FrameworkElement CreateWidget() => new StatusWidget(Link, this);

        public override IEnumerable<PageSection> CreateSections()
        {
            yield return new PageSection("Do Not Disturb", new StatusDnd(Link, this));
        }
    }
}
