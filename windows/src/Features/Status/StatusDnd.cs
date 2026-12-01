using System;

namespace Duet
{
    sealed class StatusDnd : Page
    {
        static readonly string Layout = @"
<Border Style='{DynamicResource SettingsSheet}'>
  <StackPanel Margin='0,12'>
    <Border Style='{DynamicResource SegmentGroup}' HorizontalAlignment='Stretch' Margin='0'><UniformGrid x:Name='DndOptions' Rows='1'/></Border>
    <TextBlock Style='{DynamicResource Muted}' Margin='0,10,0,0' Text='The same setting as on Home and on the phone.'/>
  </StackPanel>
</Border>";

        public StatusDnd(PhoneLink link, StatusFeature status) : base(link, new Feature[] { status }, Layout)
        {
            Options("DndOptions", "Do Not Disturb", new[] { Tuple.Create("Off", "off"), Tuple.Create("Priority", "priority"), Tuple.Create("Alarms", "alarms"), Tuple.Create("Silent", "silent") }, status.Dnd);
        }

        public override void Render()
        {
        }
    }
}
