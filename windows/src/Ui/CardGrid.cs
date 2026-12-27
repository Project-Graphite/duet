using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace Duet
{
    public sealed class CardGrid : Panel
    {
        const double Gap = 12;
        const double MinCard = 280;

        int columns = 1;
        double width;
        double[] heights = new double[0];

        protected override Size MeasureOverride(Size available)
        {
            var count = InternalChildren.Count;
            if (count == 0) return new Size();
            columns = Math.Max(1, (int)((available.Width + Gap) / (MinCard + Gap)));
            width = (available.Width - Gap * (columns - 1)) / columns;
            heights = new double[(count + columns - 1) / columns];
            for (var index = 0; index < count; index++)
            {
                InternalChildren[index].Measure(new Size(width, double.PositiveInfinity));
                heights[index / columns] = Math.Max(heights[index / columns], InternalChildren[index].DesiredSize.Height);
            }
            return new Size(available.Width, heights.Sum() + (heights.Length - 1) * Gap);
        }

        protected override Size ArrangeOverride(Size final)
        {
            var top = 0.0;
            for (var index = 0; index < InternalChildren.Count; index++)
            {
                InternalChildren[index].Arrange(new Rect(index % columns * (width + Gap), top, width, heights[index / columns]));
                if (index % columns == columns - 1) top += heights[index / columns] + Gap;
            }
            return final;
        }
    }
}
