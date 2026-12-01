using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace Duet
{
    public sealed class PageColumn : Panel
    {
        const double EmptyWidth = 760;

        double width;

        protected override Size MeasureOverride(Size available)
        {
            var shown = InternalChildren.Cast<UIElement>().Where(child => child.Visibility != Visibility.Collapsed).ToList();
            var limit = double.IsInfinity(available.Width) ? EmptyWidth : available.Width;
            var flow = shown.FirstOrDefault(child => child is SectionFlow || child is DashboardPanel);
            if (flow != null) flow.Measure(new Size(limit, double.PositiveInfinity));
            width = flow != null ? flow.DesiredSize.Width : Math.Min(EmptyWidth, limit);
            var height = 0.0;
            foreach (var child in shown)
            {
                if (child != flow) child.Measure(new Size(width, double.PositiveInfinity));
                height += child.DesiredSize.Height;
            }
            foreach (UIElement child in InternalChildren.Cast<UIElement>().Except(shown)) child.Measure(new Size(0, 0));
            return new Size(width, height);
        }

        protected override Size ArrangeOverride(Size final)
        {
            var left = Math.Max(0, (final.Width - width) / 2);
            var top = 0.0;
            foreach (UIElement child in InternalChildren)
            {
                if (child.Visibility == Visibility.Collapsed) continue;
                child.Arrange(new Rect(left, top, width, child.DesiredSize.Height));
                top += child.DesiredSize.Height;
            }
            return final;
        }
    }
}
