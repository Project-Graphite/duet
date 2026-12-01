using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Media;

namespace Duet.E2E
{
    sealed partial class Harness
    {
        sealed class LayoutFailure
        {
            public string Page, Rule, Subject, Detail;
            public readonly SortedSet<string> Themes = new SortedSet<string>();
            public readonly List<string> Conditions = new List<string>();
        }

        static readonly double[] LayoutWidths = { 760, 1024, 1366, 1920, 2560, 3840 };
        static readonly double[] LayoutScales = { 1, 1.5, 2 };

        readonly List<LayoutFailure> layoutFailures = new List<LayoutFailure>();
        readonly SortedSet<string> layoutSkipped = new SortedSet<string>();
        int layoutElements;
        int layoutTexts;

        static string Box(FrameworkElement element, FrameworkElement root)
        {
            var rect = element.TransformToAncestor(root).TransformBounds(new Rect(element.RenderSize));
            return string.Format(CultureInfo.InvariantCulture, "[x={0:0.#} y={1:0.#} w={2:0.#} h={3:0.#}]", rect.X, rect.Y, rect.Width, rect.Height);
        }

        static string Shorten(string text) => text.Length > 28 ? text.Substring(0, 28) + "..." : text;

        static string Describe(FrameworkElement element)
        {
            var text = element is TextBlock block ? " \"" + Shorten(block.Text) + "\"" : element is ContentControl control && control.Content is string content ? " \"" + Shorten(content) + "\"" : "";
            var owner = element;
            while (owner.TemplatedParent is FrameworkElement parent) owner = parent;
            var named = owner;
            while (named != null && string.IsNullOrEmpty(named.Name)) named = VisualTreeHelper.GetParent(named) as FrameworkElement;
            var where = owner != element ? " in " + owner.GetType().Name + (string.IsNullOrEmpty(owner.Name) ? "" : "#" + owner.Name) : named != null && named != element ? " under #" + named.Name : "";
            return element.GetType().Name + (string.IsNullOrEmpty(element.Name) ? "" : "#" + element.Name) + text + where;
        }

        static IEnumerable<FrameworkElement> VisibleChildren(DependencyObject parent)
        {
            for (var index = 0; index < VisualTreeHelper.GetChildrenCount(parent); index++)
                if (VisualTreeHelper.GetChild(parent, index) is FrameworkElement child && child.Visibility == Visibility.Visible && child.Opacity > 0 && child.RenderSize.Width > 0 && child.RenderSize.Height > 0) yield return child;
        }

        static bool Stacked(FrameworkElement parent, FrameworkElement first, FrameworkElement second)
        {
            if (parent is Canvas || first is AdornerLayer || second is AdornerLayer || first.Name.StartsWith("Overlay") || second.Name.StartsWith("Overlay")) return true;
            if (!(parent is Grid)) return false;
            return Crosses(Grid.GetRow(first), Grid.GetRowSpan(first), Grid.GetRow(second), Grid.GetRowSpan(second)) && Crosses(Grid.GetColumn(first), Grid.GetColumnSpan(first), Grid.GetColumn(second), Grid.GetColumnSpan(second));
        }

        static Rect Placed(FrameworkElement element)
        {
            var offset = VisualTreeHelper.GetOffset(element);
            return new Rect(offset.X, offset.Y, element.RenderSize.Width, element.RenderSize.Height);
        }

        static bool Crosses(int start, int span, int otherStart, int otherSpan) => start < otherStart + otherSpan && otherStart < start + span;

        static IEnumerable<Rect> Clips(FrameworkElement ancestor)
        {
            if (ancestor.ClipToBounds) yield return new Rect(ancestor.RenderSize);
            if (LayoutInformation.GetLayoutClip(ancestor) is Geometry clip) yield return clip.Bounds;
        }

        static bool Contains(Rect outer, Rect inner, bool vertical) => inner.Left >= outer.Left - 0.5 && inner.Right <= outer.Right + 0.5 && (!vertical || (inner.Top >= outer.Top - 0.5 && inner.Bottom <= outer.Bottom + 0.5));

        void Fail(string page, string theme, string condition, string rule, string subject, string detail)
        {
            var failure = layoutFailures.FirstOrDefault(item => item.Page == page && item.Rule == rule && item.Subject == subject);
            if (failure == null) layoutFailures.Add(failure = new LayoutFailure { Page = page, Rule = rule, Subject = subject, Detail = condition + " " + detail });
            failure.Themes.Add(theme);
            if (!failure.Conditions.Contains(condition)) failure.Conditions.Add(condition);
        }

        void CheckElement(FrameworkElement element, FrameworkElement root, string page, string theme, string condition)
        {
            var children = VisibleChildren(element).ToList();
            layoutElements++;
            if (element is TextBlock) layoutTexts++;
            for (var first = 0; first < children.Count; first++)
            {
                var one = Placed(children[first]);
                for (var second = first + 1; second < children.Count; second++)
                {
                    if (Stacked(element, children[first], children[second])) continue;
                    var two = Placed(children[second]);
                    var across = Math.Min(one.Right, two.Right) - Math.Max(one.Left, two.Left);
                    var down = Math.Min(one.Bottom, two.Bottom) - Math.Max(one.Top, two.Top);
                    if (across > 1 && down > 1)
                        Fail(page, theme, condition, "overlap", Describe(children[first]) + " <> " + Describe(children[second]), Box(children[first], root) + " " + Box(children[second], root) + " by " + across.ToString("0.#", CultureInfo.InvariantCulture) + "x" + down.ToString("0.#", CultureInfo.InvariantCulture));
                }
            }
            foreach (var child in children)
            {
                var left = VisualTreeHelper.GetOffset(child).X;
                if (left < -1 || left + child.RenderSize.Width > element.RenderSize.Width + 1)
                    Fail(page, theme, condition, "outside", Describe(child) + " outside " + Describe(element), Box(child, root) + " in " + Box(element, root));
            }
            if (!(element is TextBlock text) || text.TextTrimming != TextTrimming.None) return;
            if (LayoutInformation.GetLayoutClip(text) != null) Fail(page, theme, condition, "clipped", Describe(text), Box(text, root) + " is cut to its slot");
            for (var ancestor = VisualTreeHelper.GetParent(text) as FrameworkElement; ancestor != null; ancestor = VisualTreeHelper.GetParent(ancestor) as FrameworkElement)
            {
                var bounds = text.TransformToAncestor(ancestor).TransformBounds(new Rect(text.RenderSize));
                var scrolls = ancestor is ScrollContentPresenter;
                var clips = scrolls ? new[] { new Rect(ancestor.RenderSize) } : Clips(ancestor);
                var cut = clips.Where(clip => !Contains(clip, bounds, !scrolls)).Cast<Rect?>().FirstOrDefault();
                if (cut == null) continue;
                Fail(page, theme, condition, "clipped", Describe(text) + " by " + Describe(ancestor), Box(text, root) + " text in ancestor space " + bounds + " beyond its clip " + cut);
                break;
            }
        }

        void Walk(FrameworkElement element, FrameworkElement root, string page, string theme, string condition)
        {
            CheckElement(element, root, page, theme, condition);
            foreach (var child in VisibleChildren(element)) Walk(child, root, page, theme, condition);
        }

        void CheckLayout(MainWindow window, string page, string theme, bool narrow = false)
        {
            var root = Root(window);
            foreach (var scale in narrow ? new double[] { 1 } : LayoutScales)
                foreach (var pixels in narrow ? new double[] { 760 } : LayoutWidths)
                {
                    var width = Math.Round(pixels / scale, 1);
                    var condition = pixels + "@" + (scale * 100) + "%";
                    if (!narrow && width < window.MinWidth)
                    {
                        layoutSkipped.Add(condition + " (" + width.ToString("0.#", CultureInfo.InvariantCulture) + " DIP)");
                        continue;
                    }
                    var height = Math.Max(window.MinHeight, 768 / scale);
                    ShowRail(window, width);
                    root.Measure(new Size(width, height));
                    root.Arrange(new Rect(0, 0, width, height));
                    root.UpdateLayout();
                    Walk(root, root, page, theme, condition);
                }
            ShowRail(window, 1024);
        }

        void ReportLayout()
        {
            Console.WriteLine("layout check visited " + layoutElements + " elements, " + layoutTexts + " text blocks");
            Console.WriteLine("layout check skipped (effective width below the window's minimum): " + (layoutSkipped.Count == 0 ? "none" : string.Join(", ", layoutSkipped)));
            foreach (var failure in layoutFailures.OrderBy(item => item.Page).ThenBy(item => item.Rule))
                Console.WriteLine("LAYOUT " + failure.Page + " | " + failure.Rule + " | " + failure.Subject + " | " + failure.Detail + " | " + string.Join("/", failure.Themes) + " " + string.Join(" ", failure.Conditions));
            Expect(layoutFailures.Count == 0, "no layout failures, got " + layoutFailures.Count + " (" + string.Join(", ", layoutFailures.GroupBy(item => item.Page).Select(group => group.Key + " " + group.Count())) + ")");
        }
    }
}
