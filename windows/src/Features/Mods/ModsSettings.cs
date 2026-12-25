using System.Linq;
using System.Windows.Controls.Primitives;

namespace Duet
{
    sealed class ModsSettings : Page
    {
        readonly ModsFeature feature;

        public ModsSettings(PhoneLink link, ModsFeature feature) : base(link, new Feature[] { feature }, Build(feature.Mods.Length))
        {
            this.feature = feature;
            for (var index = 0; index < feature.Mods.Length; index++)
            {
                var mod = feature.Mods[index];
                var toggle = Find<ToggleButton>("Mod" + index);
                toggle.Content = mod.Name;
                toggle.Tag = mod.About;
                toggle.IsEnabled = mod.Problem == null;
                Toggle("Mod" + index, feature.Uses(mod), on => feature.Use(mod, on));
            }
        }

        static string Build(int mods) => "<StackPanel><TextBlock Style='{DynamicResource BodyStrong}' Margin='0,12,0,0' Text='Personal mods'/>"
            + string.Concat(Enumerable.Range(0, mods).Select(index => ViewFrame.SwitchRow("Mod" + index, "", below: "<TextBlock x:Name='ModState" + index + "' Style='{DynamicResource Muted}' Margin='0,4,0,0'/>")))
            + "</StackPanel>";

        public override void Render()
        {
            for (var index = 0; index < feature.Mods.Length; index++)
            {
                var mod = feature.Mods[index];
                Show("ModState" + index, mod.Problem != null || feature.Uses(mod));
                Text("ModState" + index, mod.Problem ?? (mod.Running ? mod.Name + " is running" : "Open " + mod.Name + " to use it"));
            }
        }
    }
}