using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace Duet
{
    sealed class PhoneTile : Border
    {
        readonly RailPage page;
        readonly RadioButton nav;
        readonly Button action;
        bool folded;

        public PhoneTile(RailPage page, RadioButton nav)
        {
            this.page = page;
            this.nav = nav;
            CornerRadius = new CornerRadius(DesignTokens.Radius.M);
            action = new Button { Content = page.Short, Style = (Style)Design.Shared["TileAction"] };
            Design.SetGlyph(action, (Geometry)Design.Shared["Icon." + page.Lead.Glyph]);
            action.Click += (s, e) => page.Primary()?.Run();
            Child = new StackPanel { Children = { action, nav } };
            Fold(false);
        }

        public void Fold(bool narrow)
        {
            folded = narrow;
            action.Visibility = folded ? Visibility.Collapsed : Visibility.Visible;
            nav.Style = (Style)Design.Shared[folded ? "RailItem" : "TileMore"];
            Margin = folded ? new Thickness(0, 0, 0, 2) : new Thickness(2, 0, 2, 0);
            if (folded) Background = Brushes.Transparent;
            else SetResourceReference(BackgroundProperty, "Surface");
        }

        public void Render(bool offered)
        {
            Visibility = offered ? Visibility.Visible : Visibility.Collapsed;
            nav.Visibility = Visibility;
            if (!offered) return;
            var next = page.Lead.Included ? page.Primary() : null;
            action.IsEnabled = next?.Enabled == true;
            action.ToolTip = next?.Label;
            AutomationProperties.SetName(action, next?.Label ?? page.Short);
            action.SetResourceReference(Control.BackgroundProperty, page.Lead.Active ? "Accent" : "Surface");
            action.SetResourceReference(Control.ForegroundProperty, page.Lead.Active ? "OnAccent" : "Text");
        }
    }
}
