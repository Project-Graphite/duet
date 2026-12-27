using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace Duet
{
    sealed class ModsFeature : Feature
    {
        public static readonly Dictionary<string, object> Elsewhere = new Dictionary<string, object>();

        readonly ModTopic[] topics;
        readonly ModAct[] acts;
        readonly ModsHost host;
        readonly ModsPhone phone;
        readonly DispatcherTimer viewing = new DispatcherTimer { Interval = TimeSpan.FromSeconds(10) };
        readonly DispatcherTimer looking = new DispatcherTimer { Interval = TimeSpan.FromSeconds(15) };
        readonly DispatcherTimer settling = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        readonly Dictionary<string, Dictionary<string, object>> lights = new Dictionary<string, Dictionary<string, object>>();
        readonly Dictionary<string, string> wanted = new Dictionary<string, string>();
        readonly HashSet<string> asking = new HashSet<string>();
        readonly HashSet<string> getting = new HashSet<string>();
        readonly HashSet<string> cancelled = new HashSet<string>();
        Dictionary<string, object>[] written = new Dictionary<string, object>[0];
        string shown;

        public ModsFeature(PhoneLink link, ModTopic[] topics, ModAct[] acts) : base(link)
        {
            this.topics = topics;
            this.acts = acts.Concat(new[]
            {
                new ModAct("notify", "show a notification on this PC", null, (mod, act) =>
                {
                    ShowToast(new Toast { Always = true, Tag = "mod " + mod.Id, Title = act.Str("title", 200) ?? mod.Name, Text = act.Str("text", 1000), Opens = false });
                    return null;
                }),
                new ModAct("phone.notify", "show a notification on your phone", this, (mod, act) => phone.Notify(mod, act.Str("title") ?? mod.Name, act.Str("text")))
            }).ToArray();
            var app = new Dictionary<string, object>
            {
                ["id"] = "duet",
                ["name"] = "Duet",
                ["version"] = AppInfo.Version,
                ["shows"] = new[] { "keys", "widgets", "pages", "notices" },
                ["topics"] = topics.Select(topic => new { id = topic.Id, about = topic.About }).ToArray(),
                ["acts"] = this.acts.Select(act => new { id = act.Id, about = act.About }).ToArray(),
                ["older_folder"] = Path.Combine(Log.DataDir, "mods"),
                ["had"] = ModsHandover.Had(link.Settings)
            };
            foreach (var other in Elsewhere) app[other.Key] = other.Value;
            host = new ModsHost(link.OnUi, app, Hear);
            host.Failed += Notify;
            phone = new ModsPhone(link, this, host);
            viewing.Tick += (s, e) => _ = TellViewing("30");
            looking.Tick += (s, e) =>
            {
                looking.Stop();
                TellShown();
            };
            settling.Tick += (s, e) =>
            {
                settling.Stop();
                foreach (var mod in Mods.Where(mod => mod.On && mod.State == "setup")) host.Send("check", "mod", mod.Id);
            };
            link.Changed += TellTopics;
            foreach (var topic in topics) topic.From.Changed += TellTopics;
        }

        public Mod[] Mods { get; private set; } = new Mod[0];

        public ModOffer[] Offers { get; private set; } = new ModOffer[0];

        public bool Ready { get; private set; }

        public string Problem => host.Problem;

        public bool PhoneIsOlder => phone.IsOlder;

        public override string Title => "Mods";

        public override string Glyph => "Puzzle";

        public override System.Windows.FrameworkElement CreateView() => new ModsView(Link, this);

        void Hear(Dictionary<string, object> said)
        {
            switch (said.Str("e"))
            {
                case "mods":
                    written = said.List("mods").ToArray();
                    Offers = said.List("offers").Select(offer => new ModOffer(offer)).ToArray();
                    Ready = true;
                    ModsHandover.Taken(Link.Settings, Mod.Texts(said, "taken"));
                    Rebuild();
                    break;
                case "lights":
                    lights[said.Str("mod")] = (Dictionary<string, object>)said["keys"];
                    Rebuild();
                    break;
                case "view":
                    phone.Drawn(said);
                    Settle();
                    break;
                case "notices":
                    phone.Waiting(said.List("notices").ToArray());
                    break;
                case "wants":
                    wanted.Clear();
                    foreach (var topic in ((Dictionary<string, object>)said["topics"]).Keys) wanted[topic] = null;
                    TellTopics();
                    break;
                case "read":
                    Read(said);
                    break;
                case "do":
                    Do(said);
                    break;
                case "said":
                    var name = Mods.FirstOrDefault(mod => mod.Id == said.Str("mod"))?.Name ?? said.Str("mod");
                    if (said.Bool("bad")) ReportError(name, said.Str("text"));
                    else ReportDone(name, said.Str("text"));
                    break;
                case "log":
                    Log.Write("mods: " + said.Str("text"));
                    break;
            }
        }

        void Rebuild()
        {
            Mods = written.Select(mod => new Mod(mod, lights.TryGetValue(mod.Str("id"), out var lit) ? lit : null)).ToArray();
            phone.Changed();
            TellShown();
            Notify();
        }

        public void TellShown()
        {
            var request = Json.Named("do", "shown",
                "widgets", phone.Widgets.ToArray(),
                "keys", phone.Keys || looking.IsEnabled ? Mods.Where(mod => mod.On).SelectMany(mod => mod.Keys, (mod, key) => mod.Id + "/" + key.Id).ToArray() : new string[0],
                "notices", phone.Notices,
                "open", phone.Open.ToArray());
            var line = Json.Write(request);
            if (line == shown) return;
            shown = line;
            host.Send(request);
        }

        public void Look()
        {
            looking.Stop();
            looking.Start();
            TellShown();
        }

        public void Settle() => settling.IsEnabled |= Mods.Any(mod => mod.On && mod.State == "setup");

        public Task<ModAnswer> Turn(Mod mod, bool on) => host.Ask("turn", "mod", mod.Id, "on", on, "agreed", mod.Fingerprint);

        public Task<ModAnswer> Fill(Mod mod, Dictionary<string, object> values) => host.Ask("settings", "mod", mod.Id, "values", values);

        public Task<ModAnswer> Check(Mod mod) => host.Ask("check", "mod", mod.Id);

        public Task<ModAnswer> Remove(Mod mod, bool data) => host.Ask("remove", "mod", mod.Id, "data", data);

        public Task<ModAnswer> Update(Mod mod) => Follow(mod.Id, mod.Name, host.Ask("update", "mod", mod.Id));

        public Task<ModAnswer> Get(ModOffer offer, bool replace) => Follow(offer.Id, offer.Name, offer.Ticket == null
            ? host.Ask("get", "mod", offer.Id, "source", offer.Source, "replace", replace)
            : host.Ask("get", "ticket", offer.Ticket, "replace", replace));

        async Task<ModAnswer> Follow(string mod, string name, Task<ModAnswer> asked)
        {
            getting.Add(mod);
            Notify();
            var answer = await asked;
            getting.Remove(mod);
            if (!cancelled.Remove(mod)) Failed(name, answer);
            Notify();
            return answer;
        }

        public bool IsGetting(string mod) => getting.Contains(mod);

        public double? Progress(string mod) => Offers.FirstOrDefault(offer => offer.Id == mod && offer.Getting != null)?.Getting;

        public bool Allows(ModOffer offer) => (offer.Fits || offer.Ticket != null) && !Mods.Any(mod => mod.Id == offer.Id && mod.Personal);

        public bool Replaces(ModOffer offer) => Mods.Any(mod => mod.Id == offer.Id && mod.Source != offer.Source);

        public IEnumerable<string> Sees(string right) => Say(right, topics.Select(topic => (topic.Id, topic.About)));

        public IEnumerable<string> Can(string right) => Say(right, acts.Select(act => (act.Id, act.About)).Append(("terminal.run", "run commands in a terminal")));

        static IEnumerable<string> Say(string right, IEnumerable<(string Id, string About)> known) =>
            right == "*" ? new[] { "everything in Duet" } : known.Where(one => one.Id == right || one.Id.StartsWith(right + ".", StringComparison.Ordinal)).Select(one => one.About).DefaultIfEmpty(right);

        public void Cancel(string mod)
        {
            cancelled.Add(mod);
            host.Send("cancel", "mod", mod);
        }

        public void Failed(string title, ModAnswer answer)
        {
            if (answer.Error != null) ReportError(answer.Error.StartsWith(title, StringComparison.Ordinal) ? Title : title, answer.Error);
        }

        public void Done(string title, string text) => ReportDone(title, text);

        public Task<ModAnswer> LookForOffers() => host.Ask("look", "fresh", true);

        public async Task<(ModOffer offer, string error)> Find(string link)
        {
            var answer = await host.Ask("find", "link", link);
            return (answer.Error == null ? new ModOffer((Dictionary<string, object>)answer.Value) : null, answer.Error);
        }

        public Task<ModAnswer> Press(Mod mod, ModKey key, string from) => host.Ask("key", "mod", mod.Id, "key", key.Id, "on", from);

        public Task View(bool on)
        {
            viewing.IsEnabled = on;
            return TellViewing(on ? "30" : "0");
        }

        Task TellViewing(string seconds)
        {
            var isFresh = phone.Keys || looking.IsEnabled;
            return Task.WhenAll(Mods.Where(mod => mod.On && mod.Viewing != null && !(isFresh && mod.State == "absent")).Select(mod => host.Ask("tell", "mod", mod.Id, "path", mod.Viewing, "text", seconds)));
        }

        public override IEnumerable<PaletteEntry> Search(string query)
        {
            var sought = query.Trim();
            var found = Mods.Where(mod => mod.On).SelectMany(mod => mod.Keys.Where(key => key.Matches(sought)), (mod, key) => (mod, key)).ToList();
            if (found.Count > 0) Look();
            return found.Where(one => one.mod.State == "ready").Select(one => new PaletteEntry(one.key.Title, one.mod.Name, ModIcon.Of(one.key.Icon), async () =>
            {
                var answer = await Press(one.mod, one.key, "pc");
                if (answer.Error != null) ReportError(one.key.Title, answer.Error);
                else if (answer.Value is string text) ReportDone(one.key.Title, text);
            }));
        }

        string Against(Feature through) =>
            through == null ? null
                : !through.Included ? through.Title + " is switched off in Duet"
                : !Link.IsConnected ? "The phone is not connected"
                : null;

        void TellTopics()
        {
            foreach (var topic in topics.Where(topic => wanted.ContainsKey(topic.Id)))
            {
                var value = topic.Read();
                var line = Json.Write(value);
                if (line == wanted[topic.Id]) continue;
                wanted[topic.Id] = line;
                host.Send("topic", "topic", topic.Id, "value", value);
            }
        }

        void Read(Dictionary<string, object> asked)
        {
            var values = new Dictionary<string, object>();
            var off = new Dictionary<string, object>();
            foreach (var name in Mod.Texts(asked, "topics"))
            {
                var topic = topics.FirstOrDefault(one => one.Id == name);
                if (topic == null) off[name] = "Duet does not have this";
                else values[name] = topic.Read();
            }
            host.Send("done", "id", asked["id"], "value", new { values, off });
        }

        async void Do(Dictionary<string, object> asked)
        {
            var mod = Mods.First(one => one.Id == asked.Str("mod"));
            var act = acts.FirstOrDefault(one => one.Id == asked.Str("act"));
            var phone = Link.Phone?.Id;
            var why = act == null ? "Duet cannot do this"
                : Against(act.Through) ?? await Agree(mod, act.Question?.Invoke(asked)) ?? Against(act.Through) ?? (Link.Phone?.Id == phone ? act.Run(mod, asked) : "Another phone is connected now");
            host.Send("done", "id", asked["id"], why == null ? "value" : "error", why);
        }

        Task<string> Agree(Mod mod, string question)
        {
            if (question == null) return Task.FromResult<string>(null);
            if (!asking.Add(mod.Id)) return Task.FromResult("The question before this one is still open");
            var agreed = new TaskCompletionSource<string>();
            void Answer(string why)
            {
                asking.Remove(mod.Id);
                agreed.SetResult(why);
            }
            var card = new Toast { Always = true, Tone = ToastTone.Asks, Tag = "mod asks " + mod.Id, Title = mod.Name, Text = question, Opens = false, Lasts = true };
            card.Buttons.Add(new ToastButton { Id = "yes", Label = "Yes" });
            card.Buttons.Add(new ToastButton { Id = "no", Label = "No" });
            card.Activated = (button, reply) => Answer(button == "yes" ? null : "The person said no");
            card.Closed = () => Answer("The person did not answer");
            ShowToast(card);
            return agreed.Task;
        }

        public override void Shutdown() => host.Close();
    }
}