using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace Duet
{
    sealed class HomeTile : Grid
    {
        const double Tall = 100;

        readonly Button action = new Button { Style = (Style)Design.Shared["Tile"] };
        readonly Action<HomeTile> render;

        public HomeTile(string name, string glyph, Action run, Action<HomeTile> render)
        {
            this.render = render;
            Height = Tall;
            action.Content = name;
            Design.SetGlyph(action, (Geometry)Design.Shared["Icon." + glyph]);
            action.Click += (s, e) => run();
            Children.Add(action);
        }

        public Button AddDoor(string page)
        {
            var door = new Button { Style = (Style)Design.Shared["TileMore"], ToolTip = "Open " + page };
            AutomationProperties.SetName(door, page);
            Children.Add(door);
            return door;
        }

        public void Render() => render(this);

        public void Show(string label, string detail, bool active, bool enabled)
        {
            action.Tag = detail;
            action.ToolTip = label;
            action.IsEnabled = enabled;
            AutomationProperties.SetName(action, label);
            AutomationProperties.SetHelpText(action, detail ?? "");
            action.SetResourceReference(Control.BackgroundProperty, active ? "Accent" : "Surface");
            action.SetResourceReference(Control.ForegroundProperty, active ? "OnAccent" : "Text");
            foreach (var door in Children) if (door is Button more && more != action) more.SetResourceReference(Control.ForegroundProperty, active ? "OnAccent" : "TextMuted");
        }
    }
}
