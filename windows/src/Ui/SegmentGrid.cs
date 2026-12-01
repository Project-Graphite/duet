using System;
using System.Windows;
using System.Windows.Controls.Primitives;

namespace Duet
{
    public sealed class SegmentGrid : UniformGrid
    {
        protected override Size MeasureOverride(Size available)
        {
            var count = InternalChildren.Count;
            var natural = 0.0;
            foreach (UIElement child in InternalChildren)
            {
                child.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                natural = Math.Max(natural, child.DesiredSize.Width);
            }
            Columns = double.IsInfinity(available.Width) || natural == 0 ? count : Math.Max(1, Math.Min(count, (int)(available.Width / natural)));
            return base.MeasureOverride(available);
        }
    }
}
