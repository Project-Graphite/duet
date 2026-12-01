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

        readonly Dictionary<UIElement, Rect> rects = new Dictionary<UIElement, Rect>();

        static int Wide(UIElement element) => GetSpan(element) == "wide" || GetSpan(element) == "large" ? 2 : 1;

        static double Most(UIElement element) => GetSpan(element) == "tall" || GetSpan(element) == "large" ? 552 : 364;

        const double MaxColumn = 640;

        static int Columns(double width) => width < 560 ? 1 : width < 1100 ? 2 : 3;

        protected override Size MeasureOverride(Size available)
        {
            var width = double.IsInfinity(available.Width) ? 1040 : available.Width;
            var columns = Columns(width);
            var columnWidth = Math.Min(MaxColumn, (width - Gap * (columns - 1)) / columns);
            width = columns * columnWidth + Gap * (columns - 1);
            rects.Clear();
            var rows = new List<List<UIElement>> { new List<UIElement>() };
            foreach (UIElement child in InternalChildren)
            {
                if (child.Visibility == Visibility.Collapsed)
                {
                    child.Measure(new Size(0, 0));
                    continue;
                }
                if (rows.Last().Sum(item => Math.Min(columns, Wide(item))) + Math.Min(columns, Wide(child)) > columns) rows.Add(new List<UIElement>());
                rows.Last().Add(child);
            }
            var top = 0.0;
            foreach (var row in rows.Where(row => row.Count > 0))
            {
                var spans = row.Select(child => Math.Min(columns, Wide(child))).ToList();
                spans[spans.Count - 1] += columns - spans.Sum();
                var unit = (width + Gap) / spans.Sum() - Gap;
                if (unit > columnWidth * 1.5 || unit < columnWidth) unit = columnWidth;
                var sizes = row.Select((child, index) => new Size(spans[index] * unit + (spans[index] - 1) * Gap, Most(child))).ToList();
                for (var index = 0; index < row.Count; index++) row[index].Measure(sizes[index]);
                var height = row.Select((child, index) => Math.Min(child.DesiredSize.Height, sizes[index].Height)).Max();
                var left = 0.0;
                for (var index = 0; index < row.Count; index++)
                {
                    rects[row[index]] = new Rect(left, top, sizes[index].Width, height);
                    left += sizes[index].Width + Gap;
                }
                top += height + Gap;
            }
            return new Size(width, Math.Max(0, top - Gap));
        }

        protected override Size ArrangeOverride(Size final)
        {
            foreach (UIElement child in InternalChildren) child.Arrange(rects.TryGetValue(child, out var rect) ? rect : new Rect());
            return final;
        }
    }
}
