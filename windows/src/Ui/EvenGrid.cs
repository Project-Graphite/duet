using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace Duet
{
    sealed class EvenGrid : Panel
    {
        const double Gap = DesignTokens.Space.S;
        const double MinimumWidth = 176;

        List<UIElement> Shown() => InternalChildren.Cast<UIElement>().Where(child => child.Visibility != Visibility.Collapsed).ToList();

        static int Columns(double width, int count) => Math.Max(1, Math.Min(count, (int)((width + Gap) / (MinimumWidth + Gap))));

        protected override Size MeasureOverride(Size available)
        {
            var shown = Shown();
            if (shown.Count == 0) return new Size(available.Width, 0);
            var columns = Columns(available.Width, shown.Count);
            foreach (var child in shown) child.Measure(new Size((available.Width - Gap * (columns - 1)) / columns, double.PositiveInfinity));
            var rows = (shown.Count + columns - 1) / columns;
            return new Size(available.Width, rows * shown.Max(child => child.DesiredSize.Height) + (rows - 1) * Gap);
        }

        protected override Size ArrangeOverride(Size final)
        {
            var shown = Shown();
            if (shown.Count == 0) return final;
            var columns = Columns(final.Width, shown.Count);
            var width = (final.Width - Gap * (columns - 1)) / columns;
            var height = shown.Max(child => child.DesiredSize.Height);
            for (var index = 0; index < shown.Count; index++) shown[index].Arrange(new Rect(index % columns * (width + Gap), index / columns * (height + Gap), width, height));
            return final;
        }
    }
}
