using System;
using System.Collections.Generic;

namespace Duet
{
    sealed class StatusFeature : Feature
    {
        public static readonly string[] DndModes = { "off", "priority", "alarms", "silent" };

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
                Notify();
            });
            link.SessionClosed += () =>
            {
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

        public override string WidgetSize => "large";

        public override bool WidgetShown => Link.Phone != null;

        public override System.Windows.FrameworkElement CreateWidget() => new StatusWidget(Link, this);
    }
}
