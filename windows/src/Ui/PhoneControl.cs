using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace Duet
{
    sealed class PhoneControl : Border
    {
        readonly RailPage page;
        readonly RadioButton nav;
        readonly Button action;

        public PhoneControl(RailPage page, RadioButton nav)
        {
            this.page = page;
            this.nav = nav;
            CornerRadius = new CornerRadius(DesignTokens.Radius.M);
            action = new Button { Style = (Style)Design.Shared["ControlAction"] };
            Design.SetGlyph(action, (Geometry)Design.Shared["Icon." + page.Lead.Glyph]);
            action.Click += (s, e) => page.Primary()?.Run();
            DockPanel.SetDock(nav, Dock.Right);
            Child = new DockPanel { Children = { nav, action } };
            Fold(false);
        }

        public void Fold(bool narrow)
        {
            action.Visibility = narrow ? Visibility.Collapsed : Visibility.Visible;
            nav.Style = (Style)Design.Shared[narrow ? "RailItem" : "ControlMore"];
            Margin = new Thickness(0, 0, 0, narrow ? 2 : 4);
            if (narrow) Background = Brushes.Transparent;
            else SetResourceReference(BackgroundProperty, "Surface");
        }

        public void Render(bool offered)
        {
            Visibility = offered ? Visibility.Visible : Visibility.Collapsed;
            nav.Visibility = Visibility;
            if (!offered) return;
            var next = page.Lead.Included ? page.Primary() : null;
            var label = next?.Label ?? page.Short;
            action.IsEnabled = next?.Enabled == true;
            action.Content = label;
            action.Tag = page.Lead.Included && page.Lead.Status != "Ready" && page.Lead.Status != "Off" ? page.Lead.Status : null;
            action.ToolTip = action.Tag;
            AutomationProperties.SetName(action, label);
            if (page.Lead.Active) action.SetResourceReference(Control.BackgroundProperty, "Accent");
            else action.Background = Brushes.Transparent;
            action.SetResourceReference(Control.ForegroundProperty, page.Lead.Active ? "OnAccent" : "Text");
        }
    }
}
