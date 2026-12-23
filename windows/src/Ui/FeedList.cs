using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace Duet
{
    sealed class FeedList : StackPanel
    {
        const int Batch = 40;

        readonly Dictionary<string, Fold> rows = new Dictionary<string, Fold>();
        readonly Dictionary<string, TextBlock> days = new Dictionary<string, TextBlock>();
        readonly HashSet<UIElement> leaving = new HashSet<UIElement>();
        readonly Button older = new Button { Style = (Style)Design.Shared["SubtleButton"], Content = "Show older", HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 8, 0, 8) };
        List<FeedItem> items = new List<FeedItem>();
        string offered;
        FeedRow answering;
        int limit = Batch;

        public FeedList()
        {
            older.Click += (s, e) =>
            {
                limit += Batch;
                Place();
            };
        }

        public int Count => items.Count;

        public IEnumerable<FeedRow> Rows => Children.OfType<Fold>().Where(fold => !leaving.Contains(fold)).Select(fold => (FeedRow)fold.Child);

        public FeedRow Row(string key) => rows.TryGetValue(key, out var fold) ? (FeedRow)fold.Child : null;

        static string Same(FeedItem item) => string.IsNullOrEmpty(item.Text) ? item.Key : item.Title + "\n" + item.Text;

        public void Show(IEnumerable<FeedItem> latest)
        {
            items = latest.GroupBy(Same).Select(group => group.First()).OrderBy(item => item.Now ? 0 : 1).ThenByDescending(item => item.Now ? DateTime.MaxValue : item.Time).ToList();
            Place();
            var newest = items.FirstOrDefault(item => item.Unread > 0 && item.Reply != null);
            var offer = newest == null ? null : newest.Key + newest.Time.Ticks;
            if (offer == offered) return;
            offered = offer;
            if (Rows.Any(row => row.Body.IsOpen && row.Replying)) return;
            if (newest != null) Toggle(answering = Row(newest.Key), true);
            else answering?.Open(false);
        }

        void Toggle(FeedRow chosen, bool open)
        {
            foreach (var row in Rows) row.Open(row == chosen && open);
        }

        Fold Built(FeedItem item)
        {
            if (rows.TryGetValue(item.Key, out var fold)) return fold;
            return rows[item.Key] = new Fold { Child = new FeedRow(row => Toggle(row, !row.Body.IsOpen)) };
        }

        TextBlock Heading(string day)
        {
            if (!days.TryGetValue(day, out var heading)) days[day] = heading = new TextBlock { Text = day, Style = (Style)Design.Shared["Section"], Margin = new Thickness(12, 20, 0, 6) };
            return heading;
        }

        void Place()
        {
            var wanted = new List<UIElement>();
            var day = DateTime.Today;
            foreach (var item in items.Take(limit))
            {
                if (!item.Now && item.Time.Date < day)
                {
                    day = item.Time.Date;
                    wanted.Add(Heading(PhoneTimes.Day(day)));
                }
                var fold = Built(item);
                ((FeedRow)fold.Child).Show(item);
                wanted.Add(fold);
            }
            if (items.Count > limit) wanted.Add(older);
            var kept = new HashSet<UIElement>(wanted);
            foreach (var gone in rows.Where(row => !kept.Contains(row.Value)).ToList())
            {
                rows.Remove(gone.Key);
                leaving.Add(gone.Value);
                gone.Value.Toggle(false, () =>
                {
                    leaving.Remove(gone.Value);
                    Children.Remove(gone.Value);
                });
            }
            foreach (var gone in Children.Cast<UIElement>().Where(child => !(child is Fold) && !kept.Contains(child)).ToList()) Children.Remove(gone);
            var at = 0;
            foreach (var element in wanted)
            {
                while (at < Children.Count && leaving.Contains(Children[at])) at++;
                if (at >= Children.Count || Children[at] != element)
                {
                    Children.Remove(element);
                    Children.Insert(Math.Min(at, Children.Count), element);
                    if (IsLoaded && element is Fold arriving) arriving.Unroll();
                }
                at++;
            }
        }
    }
}
