using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace Duet
{
    sealed class PhonePanel : Page
    {
        const double RoomForPlayer = 180;

        const string Layout = @"
<DockPanel LastChildFill='False'>
  <Border x:Name='Quiet' DockPanel.Dock='Top' CornerRadius='12' Background='{DynamicResource Surface}'>
    <ToggleButton x:Name='QuietToggle' Style='{DynamicResource ControlAction}' duet:Design.Glyph='{DynamicResource Icon.Moon}' Content='Do Not Disturb'/>
  </Border>
  <Border x:Name='Playing' DockPanel.Dock='Bottom' Padding='10,10,10,4' CornerRadius='12' Background='{DynamicResource Surface}' Visibility='Collapsed'><ContentControl x:Name='Player' Focusable='False'/></Border>
</DockPanel>";

        readonly StatusFeature status;
        readonly MediaFeature media;
        readonly MediaWidget player;

        public PhonePanel(PhoneLink link, Features features) : base(link, features.All, Layout)
        {
            status = features.All.OfType<StatusFeature>().Single();
            media = features.All.OfType<MediaFeature>().Single();
            Find<ContentControl>("Player").Content = player = new MediaWidget(link, media);
            var quiet = Find<ToggleButton>("QuietToggle");
            quiet.Click += (s, e) => status.Dnd.Set(quiet.IsChecked == true ? "priority" : "off");
            SizeChanged += (s, e) => ShowPlayer();
        }

        protected override void Shown() => player.Attach();

        protected override void Hidden() => player.Detach();

        void ShowPlayer() => Show("Playing", Link.IsConnected && media.Included && media.Present && (ActualHeight == 0 || ActualHeight >= RoomForPlayer));

        public override void Render()
        {
            var mode = status.Dnd.Value as string;
            var quiet = Find<ToggleButton>("QuietToggle");
            quiet.IsChecked = mode != null && mode != "off";
            quiet.Tag = quiet.IsChecked == true ? mode == "priority" ? "Priority only" : mode == "alarms" ? "Alarms only" : "Silent" : null;
            Show("Quiet", Link.IsConnected && status.Included && status.Dnd.Changeable);
            ShowPlayer();
        }
    }
}
