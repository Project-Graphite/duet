using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace Duet
{
    public sealed class SectionFlow : Panel
    {
        const double Gap = 24;
        const double MinColumn = 480;
        const double MaxColumn = 760;

        readonly List<Rect> rects = new List<Rect>();
        readonly List<UIElement> placed = new List<UIElement>();
        UIElement only;

        static bool Glues(UIElement element) => element is TextBlock text && (text.Style == Design.Shared["Section"] || text.Style == Design.Shared["Lead"]);

        List<List<UIElement>> Sections()
        {
            var sections = new List<List<UIElement>>();
            var pending = new List<UIElement>();
            foreach (UIElement child in InternalChildren)
            {
                if (child.Visibility == Visibility.Collapsed)
                {
                    child.Measure(new Size(0, 0));
                    continue;
                }
                pending.Add(child);
                if (Glues(child)) continue;
                sections.Add(pending);
                pending = new List<UIElement>();
            }
            if (pending.Count > 0) sections.Add(pending);
            return sections;
        }

        static int[] Split(IList<double> heights, int columns)
        {
            var best = new int[columns - 1];
            var score = double.MaxValue;
            var spread = double.MaxValue;
            var cuts = new int[columns - 1];
            Search(heights, columns - 1, 1, cuts, 0, ref best, ref score, ref spread);
            return best;
        }

        static void Search(IList<double> heights, int count, int from, int[] cuts, int index, ref int[] best, ref double score, ref double spread)
        {
            if (index == count)
            {
                var sums = new List<double>();
                var start = 0;
                foreach (var cut in cuts.Concat(new[] { heights.Count }))
                {
                    sums.Add(heights.Skip(start).Take(cut - start).Sum());
                    start = cut;
                }
                var most = sums.Max();
                var gap = most - sums.Min();
                if (most < score - 0.5 || Math.Abs(most - score) <= 0.5 && gap < spread)
                {
                    score = most;
                    spread = gap;
                    best = (int[])cuts.Clone();
                }
                return;
            }
            for (var cut = from; cut <= heights.Count - (count - index); cut++)
            {
                cuts[index] = cut;
                Search(heights, count, cut + 1, cuts, index + 1, ref best, ref score, ref spread);
            }
        }

        protected override Size MeasureOverride(Size available)
        {
            var sections = Sections();
            rects.Clear();
            placed.Clear();
            only = sections.Count == 1 && sections[0].Count == 1 && sections[0][0] is SectionFlow ? sections[0][0] : null;
            if (only != null)
            {
                only.Measure(available);
                return only.DesiredSize;
            }
            var width = double.IsInfinity(available.Width) ? MaxColumn : available.Width;
            var columns = Math.Max(1, Math.Min(Math.Min(sections.Count, 3), (int)((width + Gap) / (MinColumn + Gap))));
            var columnWidth = Math.Min(MaxColumn, (width - Gap * (columns - 1)) / columns);
            var heights = new List<double>();
            foreach (var section in sections)
            {
                var height = 0.0;
                foreach (var child in section)
                {
                    child.Measure(new Size(columnWidth, double.PositiveInfinity));
                    height += child.DesiredSize.Height;
                }
                heights.Add(height);
            }
            var cuts = columns > 1 ? Split(heights, columns) : new int[0];
            var column = 0;
            var top = 0.0;
            var tallest = 0.0;
            for (var index = 0; index < sections.Count; index++)
            {
                if (column < cuts.Length && index == cuts[column])
                {
                    column++;
                    top = 0;
                }
                foreach (var child in sections[index])
                {
                    if (top == 0 && Glues(child)) top = -((FrameworkElement)child).Margin.Top;
                    placed.Add(child);
                    rects.Add(new Rect(column * (columnWidth + Gap), top, columnWidth, child.DesiredSize.Height));
                    top += child.DesiredSize.Height;
                }
                tallest = Math.Max(tallest, top);
            }
            return new Size(columns * columnWidth + (columns - 1) * Gap, tallest);
        }

        protected override Size ArrangeOverride(Size final)
        {
            if (only != null)
            {
                only.Arrange(new Rect(new Point(), final));
                return final;
            }
            for (var index = 0; index < placed.Count; index++) placed[index].Arrange(rects[index]);
            return final;
        }
    }
}
