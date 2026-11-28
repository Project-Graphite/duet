using System;
using System.Collections.Generic;

namespace Duet
{
    static class PhoneTimes
    {
        public static DateTime? Parse(Dictionary<string, object> item, string key) =>
            item.Number(key, 0, 32503680000000) is long milliseconds ? DateTimeOffset.FromUnixTimeMilliseconds(milliseconds).LocalDateTime : (DateTime?)null;

        public static string Short(DateTime time) =>
            time.Date == DateTime.Today ? time.ToString("HH:mm") : time.Year == DateTime.Today.Year ? time.ToString("d MMM") : time.ToString("d MMM yyyy");

        public static string Day(DateTime time) =>
            time.Date == DateTime.Today ? "Today" : time.Date == DateTime.Today.AddDays(-1) ? "Yesterday" : time.Year == DateTime.Today.Year ? time.ToString("dddd d MMM") : time.ToString("d MMM yyyy");
    }
}
