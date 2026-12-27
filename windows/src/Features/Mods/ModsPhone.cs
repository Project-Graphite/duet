using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Windows.Threading;

namespace Duet
{
    sealed class Pace
    {
        readonly DispatcherTimer timer = new DispatcherTimer();
        readonly Func<double> pause;
        readonly Action send;
        bool due;

        public Pace(Func<double> pause, Action send)
        {
            this.pause = pause;
            this.send = send;
            timer.Tick += (s, e) => Flush();
        }

        public void Soon()
        {
            due = true;
            if (!timer.IsEnabled) Flush();
        }

        public void Now()
        {
            due = true;
            Flush();
        }

        void Flush()
        {
            timer.Stop();
            if (!due) return;
            due = false;
            send();
            timer.Interval = TimeSpan.FromSeconds(pause());
            timer.Start();
        }

        public void Stop()
        {
            due = false;
            timer.Stop();
        }
    }

    sealed class ModsPhone
    {
        const int Version = 2;
        const string TooLong = "Too long to show here";

        sealed class PhoneView
        {
            public long Id;
            public string Mod;
            public string Widget;
            public object With;
            public string Place;
            public Pace Pace;
            public Dictionary<string, object> Latest;
            public string Sent;
            public Dictionary<string, string> Rows = new Dictionary<string, string>();
            public readonly DispatcherTimer Again = new DispatcherTimer();
            public bool IsAsking;
            public bool IsThere;
            public bool IsOver;

            public void End()
            {
                IsOver = true;
                Again.Stop();
                Pace.Stop();
            }
        }

        readonly PhoneLink link;
        readonly ModsFeature feature;
        readonly ModsHost host;
        readonly Func<double> pause;
        readonly Pace modsPace;
        readonly Pace noticesPace;
        readonly DispatcherTimer presence = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        readonly Dictionary<string, Dictionary<string, object>> widgets = new Dictionary<string, Dictionary<string, object>>();
        List<PhoneView> views = new List<PhoneView>();
        Dictionary<string, object>[] notices = new Dictionary<string, object>[0];
        string sentMods;
        string sentNotices;
        bool speaks;
        int session;

        public ModsPhone(PhoneLink link, ModsFeature feature, ModsHost host)
        {
            this.link = link;
            this.feature = feature;
            this.host = host;
            pause = () => link.SavingData ? 3 : 0.5;
            modsPace = new Pace(pause, SendMods);
            noticesPace = new Pace(pause, SendNotices);
            presence.Tick += (s, e) => noticesPace.Soon();
            link.Connected += () =>
            {
                Reset();
                link.Send(ModsHandover.NoAgents);
            };
            link.SessionClosed += Reset;
            link.On("modsLook", message =>
            {
                speaks = message.Number("v", Version, int.MaxValue) != null;
                if (!speaks) feature.Look();
                modsPace.Now();
            });
            link.On("modsShown", Show);
            link.On("modAsk", Ask);
            link.On("modPress", Press);
        }

        public bool Keys { get; private set; }

        public bool IsOlder => sentMods != null && !speaks;

        public bool Notices { get; private set; }

        public IEnumerable<string> Widgets => views.Where(view => view.Widget != null).Select(view => view.Mod + "/" + view.Widget).Distinct();

        public IEnumerable<object> Open => views.Where(view => view.Widget == null).GroupBy(view => view.Mod + " " + view.Place).Select(same => new { mod = same.First().Mod, with = same.First().With });

        void Reset()
        {
            session++;
            speaks = Keys = Notices = false;
            sentMods = sentNotices = null;
            modsPace.Stop();
            noticesPace.Stop();
            presence.Stop();
            foreach (var view in views) view.End();
            views.Clear();
            feature.TellShown();
        }

        public void Changed()
        {
            foreach (var gone in widgets.Keys.Where(place => !feature.Mods.Any(mod => mod.On && place.StartsWith(mod.Id + "/", StringComparison.Ordinal))).ToList()) widgets.Remove(gone);
            foreach (var view in views.Where(view => view.Widget == null).ToList())
            {
                if (!IsReady(view)) view.IsThere = false;
                else if (!view.IsThere && !view.IsAsking) Fetch(view);
            }
            if (sentMods != null) modsPace.Soon();
        }

        bool IsReady(PhoneView view) => feature.Mods.Any(mod => mod.Id == view.Mod && mod.On && mod.State == "ready");

        void SendMods()
        {
            var on = feature.Mods.Where(mod => mod.On).ToList();
            var message = Json.Message("mods", "v", Version,
                "mods", on.Select(mod => new { id = mod.Id, name = mod.Name, icon = mod.Icon, state = mod.State, words = mod.Words, widgets = mod.Widgets }).ToArray(),
                "keys", on.SelectMany(mod => mod.Keys, (mod, key) => new { id = mod.Id + "." + key.Id, title = key.Title, icon = key.Icon, app = mod.Name, tile = key.Tile, running = mod.State == "ready", on = key.On }).ToArray());
            var line = Json.Write(message);
            if (line != sentMods && link.Send(message)) sentMods = line;
        }

        void Show(Dictionary<string, object> message)
        {
            var isNew = message.Bool("notices") && !Notices;
            Keys = message.Bool("keys");
            Notices = message.Bool("notices");
            if (!Notices) noticesPace.Stop();
            var before = views;
            views = message.List("views").Where(shown => shown.Str("mod") != null && shown.Long("id") > 0).GroupBy(shown => shown.Long("id"))
                .Select(shown => before.Find(view => view.Id == shown.Key) ?? NewView(shown.Key, shown.First())).ToList();
            foreach (var gone in before.Except(views)) gone.End();
            feature.TellShown();
            foreach (var view in views.Except(before).ToList())
            {
                if (view.Widget == null) Fetch(view);
                else if (widgets.TryGetValue(view.Mod + "/" + view.Widget, out var known)) Give(view, known, true);
            }
            if (isNew)
            {
                sentNotices = null;
                noticesPace.Now();
            }
            WatchPresence();
        }

        PhoneView NewView(long id, Dictionary<string, object> shown)
        {
            var view = new PhoneView { Id = id, Mod = shown.Str("mod"), Widget = shown.Str("widget"), With = shown.TryGetValue("with", out var with) ? with : null };
            view.Place = Json.Sorted(view.With);
            view.Pace = new Pace(pause, () => Send(view));
            view.Again.Tick += (s, e) => Fetch(view);
            return view;
        }

        async void Fetch(PhoneView view)
        {
            view.Again.Stop();
            view.IsAsking = true;
            var answer = await host.Ask("open", "mod", view.Mod, "with", view.With, "on", "device");
            if (view.IsOver) return;
            view.IsAsking = false;
            view.IsThere = IsReady(view);
            Give(view, answer.Value as Dictionary<string, object> ?? Json.Named("problem", answer.Error ?? "Nothing to show here"), true);
        }

        void Give(PhoneView view, Dictionary<string, object> latest, bool atOnce)
        {
            view.Latest = latest;
            if (view.Widget == null && latest.Number("again", 1, int.MaxValue) is long again)
            {
                view.Again.Interval = TimeSpan.FromMilliseconds(Math.Max(500, again));
                view.Again.Start();
            }
            if (atOnce) view.Pace.Now();
            else view.Pace.Soon();
        }

        void Send(PhoneView view)
        {
            var whole = Json.Write(view.Latest);
            if (whole == view.Sent) return;
            var rows = new Dictionary<string, string>();
            var changed = new Dictionary<string, object>(view.Latest);
            if (view.Latest.TryGetValue("rows", out var all) && all is object[] list) changed["rows"] = list.Select(row =>
            {
                if (!(row is Dictionary<string, object> fields && fields.TryGetValue("id", out var name) && name is string id)) return row;
                rows[id] = Json.Sorted(row);
                return view.Rows.TryGetValue(id, out var before) && before == rows[id] ? new { same = id } : row;
            }).ToArray();
            if (!link.Send(Json.Message("modView", "id", view.Id, "view", changed)))
            {
                rows.Clear();
                link.Send(Json.Message("modView", "id", view.Id, "view", Json.Named("problem", TooLong)));
            }
            view.Sent = whole;
            view.Rows = rows;
        }

        public void Drawn(Dictionary<string, object> drawn)
        {
            var mod = drawn.Str("mod");
            var widget = drawn.Str("widget");
            if (!(drawn["view"] is Dictionary<string, object> latest)) return;
            if (widget != null) widgets[mod + "/" + widget] = latest;
            var place = widget == null ? Json.Sorted(drawn["with"]) : null;
            foreach (var view in views.Where(view => view.Mod == mod && view.Widget == widget && (widget != null || view.Place == place))) Give(view, latest, false);
        }

        async void Ask(Dictionary<string, object> message)
        {
            if (!(message.Number("request", 1, long.MaxValue) is long request)) return;
            var what = message.Str("what");
            if (what != "press" && what != "open")
            {
                link.Send(Json.Message("modAnswer", "request", request, "error", "Update Duet on your PC to do this"));
                return;
            }
            var ask = Json.Named("do", what, "mod", message.Str("mod") ?? "", "on", "device");
            foreach (var field in new[] { "with", "text", "chosen", "once" })
                if (message.TryGetValue(field, out var value) && value != null) ask[field] = value;
            var asked = session;
            var answer = await host.Ask(ask);
            if (session != asked) return;
            var said = answer.Error == null ? Json.Message("modAnswer", "request", request, "value", answer.Value) : Json.Message("modAnswer", "request", request, "error", answer.Error);
            if (!link.Send(said)) link.Send(Json.Message("modAnswer", "request", request, "error", TooLong));
        }

        async void Press(Dictionary<string, object> message)
        {
            if (!(message.Number("request", 1, long.MaxValue) is long request)) return;
            var name = message.Str("key") ?? "";
            var mod = feature.Mods.FirstOrDefault(one => name.StartsWith(one.Id + ".", StringComparison.Ordinal));
            var key = mod?.Keys.FirstOrDefault(one => name == mod.Id + "." + one.Id);
            if (key == null) return;
            var asked = session;
            var answer = await feature.Press(mod, key, "device");
            if (session != asked) return;
            if (!link.Send(Json.Message("modPressed", "request", request, "ok", answer.Error == null, "text", answer.Error ?? answer.Value as string)))
                link.Send(Json.Message("modPressed", "request", request, "ok", answer.Error == null, "text", TooLong));
        }

        public void Waiting(Dictionary<string, object>[] waiting)
        {
            notices = waiting.Where(notice =>
            {
                if (Encoding.UTF8.GetByteCount(Json.Write(notice)) <= ModsHost.ViewBytes) return true;
                Log.Write("mods: a notice of " + notice.Str("mod") + " is too long and is left out");
                return false;
            }).ToArray();
            WatchPresence();
            if (Notices) noticesPace.Soon();
        }

        void WatchPresence() => presence.IsEnabled = Notices && notices.Any(notice => notice.Bool("away") || notice.ContainsKey("until"));

        void SendNotices()
        {
            var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            var idle = (long)PcInput.Idle().TotalMilliseconds;
            var isUsed = !link.DesktopLocked && idle < ModsHost.AwayMilliseconds;
            var waiting = notices.Where(notice => !(notice.Number("until", 0, long.MaxValue) <= now) && !(notice.Bool("away") && (isUsed || notice.Number("at", 0, long.MaxValue) <= now - idle))).ToArray();
            var whole = Json.Write(waiting);
            if (whole == sentNotices) return;
            sentNotices = whole;
            var part = new List<object>();
            var size = 0;
            foreach (var notice in waiting)
            {
                var length = Encoding.UTF8.GetByteCount(Json.Write(notice));
                if (part.Count > 0 && size + length > ModsHost.ViewBytes)
                {
                    link.Send(Json.Message("modNotices", "notices", part.ToArray(), "more", true));
                    part.Clear();
                    size = 0;
                }
                part.Add(notice);
                size += length;
            }
            link.Send(Json.Message("modNotices", "notices", part.ToArray()));
        }

        public string Notify(Mod mod, string title, string text) =>
            !speaks ? "Update Duet on the phone to show this there"
                : !Notices ? "The phone shows no notifications from mods now"
                : link.Send(Json.Message("modNotify", "mod", mod.Id, "title", title, "text", text)) ? null : "This is too long for a notification";
    }
}
