using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace Duet
{
    public sealed class DashboardPanel : Panel
    {
        public static readonly DependencyProperty SpanProperty = DependencyProperty.RegisterAttached("Span", typeof(string), typeof(DashboardPanel), new FrameworkPropertyMetadata("small", FrameworkPropertyMetadataOptions.AffectsParentMeasure));

        public static string GetSpan(UIElement element) => (string)element.GetValue(SpanProperty);

        public static void SetSpan(UIElement element, string value) => element.SetValue(SpanProperty, value);

        const double Gap = 12;
        const double Hole = 48;

        readonly Dictionary<UIElement, Rect> rects = new Dictionary<UIElement, Rect>();

        static int Wide(string span) => span == "wide" || span == "large" ? 2 : 1;

        static double Most(string span) => span == "tall" || span == "large" ? 552 : 364;

        static int Columns(double width) => width < 560 ? 1 : width < 1100 ? 2 : width < 1260 ? 3 : 4;

        static double Top(double[] bottoms, int start, int wide) => bottoms.Skip(start).Take(wide).Max();

        static double Gaps(double[] bottoms, int start, int wide) => wide * Top(bottoms, start, wide) - bottoms.Skip(start).Take(wide).Sum();

        protected override Size MeasureOverride(Size available)
        {
            var width = double.IsInfinity(available.Width) ? 1040 : available.Width;
            var columns = Columns(width);
            var columnWidth = (width - Gap * (columns - 1)) / columns;
            var bottoms = new double[columns];
            int wideOf(UIElement child) => Math.Min(columns, Wide(GetSpan(child)));
            int startOf(UIElement child) => Enumerable.Range(0, columns - wideOf(child) + 1).OrderBy(start => Top(bottoms, start, wideOf(child))).First();
            rects.Clear();
            var waiting = new List<UIElement>();
            foreach (UIElement child in InternalChildren)
            {
                if (child.Visibility == Visibility.Collapsed) child.Measure(new Size(0, 0));
                else waiting.Add(child);
            }
            while (waiting.Count > 0)
            {
                var next = waiting[0];
                if (wideOf(next) > 1 && Gaps(bottoms, startOf(next), wideOf(next)) > Hole) next = waiting.FirstOrDefault(other => wideOf(other) == 1) ?? next;
                waiting.Remove(next);
                var wide = wideOf(next);
                var start = startOf(next);
                var top = Top(bottoms, start, wide);
                var size = new Size(wide * columnWidth + (wide - 1) * Gap, Most(GetSpan(next)));
                next.Measure(size);
                var rect = new Rect(start * (columnWidth + Gap), top, size.Width, Math.Min(next.DesiredSize.Height, size.Height));
                rects[next] = rect;
                for (var column = start; column < start + wide; column++) bottoms[column] = rect.Bottom + Gap;
            }
            return new Size(width, Math.Max(0, bottoms.Max() - Gap));
        }

        protected override Size ArrangeOverride(Size final)
        {
            foreach (UIElement child in InternalChildren) child.Arrange(rects.TryGetValue(child, out var rect) ? rect : new Rect());
            return final;
        }
    }
}
