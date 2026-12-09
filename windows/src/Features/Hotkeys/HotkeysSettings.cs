using System.Linq;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;

namespace Duet
{
    sealed class HotkeysSettings : Page
    {
        readonly HotkeysFeature hotkeys;
        int capturing = -1;
        string hint;

        public HotkeysSettings(PhoneLink link, HotkeysFeature hotkeys) : base(link, new Feature[] { hotkeys }, Build(hotkeys.Bindings))
        {
            this.hotkeys = hotkeys;
            for (var index = 0; index < hotkeys.Bindings.Length; index++)
            {
                var position = index;
                var binding = hotkeys.Bindings[index];
                var button = Find<Button>("Chord" + index);
                AutomationProperties.SetName(button, binding.Label + " shortcut");
                button.Click += (s, e) =>
                {
                    capturing = position;
                    hint = null;
                    Render();
                };
                button.PreviewKeyDown += (s, e) => Capture(position, e);
                button.LostKeyboardFocus += (s, e) =>
                {
                    if (capturing != position) return;
                    capturing = -1;
                    Render();
                };
                AutomationProperties.SetName(Find<Button>("Reset" + index), "Reset " + binding.Label + " shortcut");
                On("Reset" + index, () => hotkeys.Reset(binding));
            }
        }

        static string Build(HotkeyBinding[] bindings) => "<StackPanel>"
            + "<TextBlock Style='{DynamicResource BodyStrong}' Margin='0,12,0,0' Text='Global shortcuts'/>"
            + "<TextBlock Style='{DynamicResource Muted}' Margin='0,2,0,0' Text='They work from any app while Duet runs. Click a shortcut, then press the keys you want. Backspace turns it off and Esc cancels.'/>"
            + string.Concat(bindings.Select((binding, index) => ViewFrame.LabelledRow(
                "<StackPanel VerticalAlignment='Center'><TextBlock Style='{DynamicResource SettingLabel}' Text='" + binding.Label + "'/>"
                + "<TextBlock x:Name='Problem" + index + "' Style='{DynamicResource Muted}' Foreground='{DynamicResource Danger}' Visibility='Collapsed'/></StackPanel>",
                "<StackPanel Grid.Column='1' Orientation='Horizontal' Margin='12,0,0,0'><Button x:Name='Chord" + index + "' Style='{DynamicResource Button}' MinWidth='136'/>"
                + "<Button x:Name='Reset" + index + "' Style='{DynamicResource SubtleButton}' Margin='8,0,0,0' Content='Reset'/></StackPanel>")))
            + "</StackPanel>";

        void Capture(int index, KeyEventArgs e)
        {
            if (capturing != index) return;
            e.Handled = true;
            var key = e.Key == Key.System ? e.SystemKey : e.Key;
            if (key == Key.Escape)
            {
                capturing = -1;
                Render();
                return;
            }
            if (key == Key.Back || key == Key.Delete)
            {
                capturing = -1;
                hotkeys.Assign(hotkeys.Bindings[index], null);
                return;
            }
            if (key == Key.None || key == Key.ImeProcessed || key == Key.DeadCharProcessed || (key >= Key.LeftShift && key <= Key.RightAlt) || key == Key.LWin || key == Key.RWin) return;
            var chord = Chord.Pressed(Keyboard.Modifiers, key);
            if (!chord.Valid)
            {
                hint = "Include Ctrl, Alt or the Windows key so typing isn't taken over.";
                Render();
                return;
            }
            capturing = -1;
            hotkeys.Assign(hotkeys.Bindings[index], chord);
        }

        public override void Render()
        {
            for (var index = 0; index < hotkeys.Bindings.Length; index++)
            {
                var binding = hotkeys.Bindings[index];
                var button = Find<Button>("Chord" + index);
                var label = capturing == index ? "Press keys…" : hotkeys.ChordOf(binding)?.ToString() ?? "Off";
                if (!Equals(button.Content, label)) Design.Settle(button);
                button.Content = label;
                var problem = capturing == index ? hint : binding.Problem;
                Text("Problem" + index, problem ?? "");
                Show("Problem" + index, problem != null);
                Show("Reset" + index, hotkeys.Customised(binding));
            }
        }
    }
}
