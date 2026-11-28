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

        public const double Cell = 176;
        const double Gap = 12;
        const double MinColumn = 240;

        readonly Dictionary<UIElement, Rect> placed = new Dictionary<UIElement, Rect>();

        static int Wide(string span) => span == "wide" || span == "large" ? 2 : 1;

        static int Tall(string span) => span == "tall" || span == "large" ? 2 : 1;

        protected override Size MeasureOverride(Size available)
        {
            var width = double.IsInfinity(available.Width) ? MinColumn * 3 + Gap * 2 : available.Width;
            var columns = Math.Max(1, Math.Min(4, (int)((width + Gap) / (MinColumn + Gap))));
            var columnWidth = (width - Gap * (columns - 1)) / columns;
            placed.Clear();
            var taken = new List<bool[]>();
            var rows = 0;
            foreach (UIElement child in InternalChildren)
            {
                if (child.Visibility == Visibility.Collapsed)
                {
                    child.Measure(new Size(0, 0));
                    continue;
                }
                var wide = Math.Min(columns, Wide(GetSpan(child)));
                var tall = Tall(GetSpan(child));
                for (var row = 0; ; row++)
                {
                    var column = Enumerable.Range(0, columns - wide + 1).Where(start => Free(taken, row, start, wide, tall)).Cast<int?>().FirstOrDefault();
                    if (column == null) continue;
                    for (var r = row; r < row + tall; r++)
                    {
                        while (taken.Count <= r) taken.Add(new bool[columns]);
                        for (var c = column.Value; c < column.Value + wide; c++) taken[r][c] = true;
                    }
                    var rect = new Rect(column.Value * (columnWidth + Gap), row * (Cell + Gap), wide * columnWidth + (wide - 1) * Gap, tall * Cell + (tall - 1) * Gap);
                    placed[child] = rect;
                    child.Measure(rect.Size);
                    rows = Math.Max(rows, row + tall);
                    break;
                }
            }
            return new Size(width, rows == 0 ? 0 : rows * Cell + (rows - 1) * Gap);
        }

        static bool Free(List<bool[]> taken, int row, int column, int wide, int tall)
        {
            for (var r = row; r < row + tall; r++)
                for (var c = column; c < column + wide; c++)
                    if (r < taken.Count && taken[r][c]) return false;
            return true;
        }

        protected override Size ArrangeOverride(Size final)
        {
            foreach (UIElement child in InternalChildren) child.Arrange(placed.TryGetValue(child, out var rect) ? rect : new Rect());
            return final;
        }
    }
}
