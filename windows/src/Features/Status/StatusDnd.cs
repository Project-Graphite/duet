using System;

namespace Duet
{
    sealed class StatusDnd : Page
    {
        static readonly string Layout = ViewFrame.Sheet(ViewFrame.SettingRow("Mode", ViewFrame.Segments("DndOptions"), true));

        public StatusDnd(PhoneLink link, StatusFeature status) : base(link, new Feature[] { status }, Layout)
        {
            Options("DndOptions", "Do Not Disturb", new[] { Tuple.Create("Off", "off"), Tuple.Create("Priority", "priority"), Tuple.Create("Alarms", "alarms"), Tuple.Create("Silent", "silent") }, status.Dnd);
        }

        public override void Render()
        {
        }
    }
}
