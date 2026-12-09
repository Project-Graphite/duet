using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace Duet
{
    sealed class ActionRow : Panel
    {
        const double Gap = 8;

        readonly Style chip;
        readonly Button more;
        readonly Popup menu = new Popup { StaysOpen = false, Placement = PlacementMode.Bottom, AllowsTransparency = true };
        readonly StackPanel items = new StackPanel();
        readonly Border frame;
        List<ButtonBase> hidden = new List<ButtonBase>();
        List<ButtonBase> shown = new List<ButtonBase>();

        public ActionRow(Style chip)
        {
            this.chip = chip;
            more = new Button { Style = chip, Content = "More", Margin = new Thickness(0) };
            AutomationProperties.SetName(more, "More actions");
            more.Click += (s, e) => Open();
            menu.PlacementTarget = more;
            frame = new Border { CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(1), Padding = new Thickness(8, 8, 8, 4), LayoutTransform = Design.Zoom, Child = items };
            frame.SetResourceReference(Border.BackgroundProperty, "SurfaceRaised");
            frame.SetResourceReference(Border.BorderBrushProperty, "OutlineStrong");
            menu.Child = frame;
            Children.Add(menu);
            Children.Add(more);
        }

        public void Add(ButtonBase action) => Children.Add(action);

        void Open()
        {
            items.Children.Clear();
            foreach (var action in hidden)
            {
                var entry = new Button { Style = chip, Content = action.Content, Margin = new Thickness(0, 0, 0, 4), HorizontalAlignment = HorizontalAlignment.Stretch };
                Design.SetGlyph(entry, Design.GetGlyph(action));
                entry.Click += (s, e) =>
                {
                    menu.IsOpen = false;
                    action.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                };
                items.Children.Add(entry);
            }
            menu.IsOpen = true;
            Design.Enter(frame);
            Design.Pop(frame);
        }

        protected override Size MeasureOverride(Size available)
        {
            var actions = Children.OfType<ButtonBase>().Where(child => child != more && child.Visibility == Visibility.Visible).ToList();
            var infinite = new Size(double.PositiveInfinity, double.PositiveInfinity);
            foreach (var action in actions) action.Measure(infinite);
            more.Measure(infinite);
            var width = double.IsInfinity(available.Width) ? double.MaxValue : available.Width;
            var all = actions.Sum(action => action.DesiredSize.Width) + Gap * Math.Max(0, actions.Count - 1);
            shown = actions;
            hidden = new List<ButtonBase>();
            if (all > width)
            {
                var used = more.DesiredSize.Width;
                shown = actions.TakeWhile((action, index) =>
                {
                    used += Gap + action.DesiredSize.Width;
                    return used <= width;
                }).ToList();
                hidden = actions.Skip(shown.Count).ToList();
            }
            return new Size(Math.Min(width, all + (hidden.Count > 0 ? Gap + more.DesiredSize.Width : 0)), actions.Concat(new[] { more }).Max(action => action.DesiredSize.Height));
        }

        protected override Size ArrangeOverride(Size final)
        {
            var left = 0.0;
            foreach (var child in Children.OfType<ButtonBase>().Where(child => child != more).Concat(new[] { more }))
            {
                var place = child == more ? hidden.Count > 0 : shown.Contains(child);
                child.Focusable = place;
                child.IsHitTestVisible = place;
                child.Opacity = place ? 1 : 0;
                AutomationProperties.SetIsOffscreenBehavior(child, place ? IsOffscreenBehavior.Default : IsOffscreenBehavior.Offscreen);
                child.Arrange(new Rect(place ? left : 0, 0, child.DesiredSize.Width, final.Height));
                if (place) left += child.DesiredSize.Width + Gap;
            }
            menu.Arrange(new Rect());
            return final;
        }
    }
}
