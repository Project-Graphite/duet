using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Duet.E2E
{
    sealed partial class Harness
    {
        long modAsks;

        async Task WorkshopOn()
        {
            if (phone == null && fake == null) await FakePair();
            if (!Of<ModsFeature>().Mods.Any(mod => mod.Id == Workshop.Id)) Workshop.Install(Path.Combine(Workshop.Shared, Workshop.Id), Workshop.Written());
            if (Of<ModsFeature>().Mods.SingleOrDefault(mod => mod.Id == Workshop.Id)?.State != "ready") await SwitchMod(Workshop.Id, true);
            await ModIs(Workshop.Id, "ready");
        }

        static Dictionary<string, object> Shown(long id, string widget) => Json.Named("id", id, "mod", Workshop.Id, "widget", widget);

        static Dictionary<string, object> Opened(long id, string sheet) => Json.Named("id", id, "mod", Workshop.Id, "with", Json.Named("sheet", sheet));

        void PhoneShows(bool keys, bool notices, params object[] views) => fakeSession.Write(Json.Message("modsShown", "keys", keys, "notices", notices, "views", views));

        long Press(Dictionary<string, object> with, params object[] fields)
        {
            fakeSession.Write(Json.Message("modAsk", new object[] { "request", ++modAsks, "mod", Workshop.Id, "what", "press", "with", with }.Concat(fields).ToArray()));
            return modAsks;
        }

        Task<ModAnswer> AskWorkshop(Dictionary<string, object> with) => ((ModsHost)typeof(ModsFeature).GetField("host", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(Of<ModsFeature>())).Ask("press", "mod", Workshop.Id, "with", with, "on", "device");

        void ModSays(params object[] messages) => _ = phone == null ? Press(Json.Named("say", messages)) : (object)AskWorkshop(Json.Named("say", messages));

        Task<Dictionary<string, object>> Answered(long request) => PcSent("the answer to " + request, message => message.Str("t") == "modAnswer" && message.Long("request") == request);

        async Task<Dictionary<string, object>> Viewed(long id, Func<Dictionary<string, object>, bool> matches = null)
        {
            Dictionary<string, object> view = null;
            await PcSent("view " + id, message => message.Str("t") == "modView" && message.Long("id") == id && (view = (Dictionary<string, object>)message["view"]) != null && (matches == null || matches(view)));
            return view;
        }

        static int HeardOf(string what, Func<Dictionary<string, object>, bool> matches) => Workshop.Heard().Count(said => (said.Str("t") == "ask" ? said.Str("what") : said.Str("t")) == what && matches(said));

        static string Rows(Dictionary<string, object> view) => string.Join(" | ", view.List("rows").Select(row => row.Str("same") != null ? "same " + row.Str("same") : row.Str("title") ?? row.Str("text")));

        async Task NewSession(bool isOld = false)
        {
            await AcceptFakeReconnect();
            fakeSession.Write(isOld ? Json.Message("modsLook") : Json.Message("modsLook", "v", 2));
        }

        async Task FakeModsLink()
        {
            await WorkshopOn();
            await NewSession();
            var gone = await PcSent("no agents for a phone with Duet 3.0", message => message.Str("t") == "beacon");
            Expect(!gone.Bool("available") && gone.Str("reason") == "off", "the Agents tab of Duet 3.0 to go away, got " + Json.Write(gone));
            var mods = await PcSent("the mods", message => message.Str("t") == "mods");
            var bench = mods.List("mods").Single(mod => mod.Str("id") == Workshop.Id);
            var key = mods.List("keys").Single(one => one.Str("app") == "Workshop");
            Expect(mods.Long("v") == 2 && bench.Str("name") == "Workshop" && bench.Str("icon") == "dashboard" && bench.Str("state") == "ready" && bench.List("widgets").Select(widget => widget.Str("id")).SequenceEqual(new[] { "jobs", "next" }) && bench.List("widgets").First().Bool("page"),
                "the mod with its widgets, got " + Json.Write(mods));
            Expect(key.Str("id") == "workshop.sharpen" && key.Str("title") == "Sharpen" && key.Bool("tile") && key.Bool("running") && !key.Bool("on"), "its key, got " + Json.Write(key));

            PhoneShows(true, false, Shown(1, "jobs"));
            Expect(Rows(await Viewed(1)) == "Mend the chair | Paint the door", "a widget to come whole at first");
            Expect(HeardOf("shown", said => Mod.Texts(said, "widgets").Contains("jobs") && Mod.Texts(said, "keys").Contains("sharpen")) == 1, "the mod to hear what the phone shows");
            ModSays(Json.Message("show", "widget", "jobs", "view", Json.Named("title", "Jobs", "rows", new object[] { Json.Named("id", "b", "title", "Paint the door", "value", "Done"), Json.Named("id", "a", "title", "Mend the chair", "sub", "Two legs", "open", Json.Named("sheet", "a")) })));
            Expect(Rows(await Viewed(1)) == "Paint the door | same a", "only the row that changed, in the new order");
            ModSays(Json.Message("show", "widget", "jobs", "view", Json.Named("problem", "The bench is locked")));
            Expect((await Viewed(1)).Str("problem") == "The bench is locked" && (await Of<ModsFeature>().Check(Of<ModsFeature>().Mods.Single(mod => mod.Id == Workshop.Id))).Error == "The bench is locked", "the mod to say what is wrong");
            await ModIs(Workshop.Id, "setup");
            ModSays(Json.Message("show", "widget", "jobs", "view", Json.Named("rows", new object[] { Json.Named("title", "Open again") })));
            await ModIs(Workshop.Id, "ready");

            await Task.Delay(700);
            ModSays(Enumerable.Range(1, 40).Select(number => (object)Json.Message("show", "widget", "jobs", "view", Json.Named("rows", new object[] { Json.Named("title", "Turn " + number) }))).ToArray());
            var turns = new List<string>();
            for (var last = ""; last != "Turn 40"; turns.Add(last)) last = Rows(await Viewed(1));
            Expect(turns.Count <= 3, "only the newest of forty quick changes, got " + string.Join(", ", turns));

            PhoneShows(true, false, Shown(1, "jobs"), Shown(2, "jobs"), Opened(3, "a"), Opened(4, "gone"));
            Expect(Rows(await Viewed(2)) == "Turn 40", "a view that comes on the screen again to be there at once");
            var sheet = await Viewed(3);
            Expect(sheet.Str("about") == "job/a" && Rows(sheet) == "Cut the board | Oil the hinge | Mind your fingers", "a sheet to be opened, got " + Json.Write(sheet));
            Expect((await Viewed(4)).Str("problem") == "That job is off the bench", "the mod's own words when a sheet cannot be opened");
            var changed = Workshop.Sheet("a", "Paint the hinge");
            changed["again"] = 700;
            ModSays(Json.Message("show", "with", Json.Named("sheet", "a"), "view", changed));
            Expect(Rows(await Viewed(3)) == "same first | Paint the hinge | Mind your fingers", "the changed row of the sheet");
            Expect(Rows(await Viewed(3)) == "same first | Oil the hinge | Mind your fingers" && HeardOf("open", said => ((Dictionary<string, object>)said["with"]).Str("sheet") == "a") == 2, "Duet to ask again for a view with again");

            ModSays(Json.Message("show", "with", Json.Named("sheet", "a"), "view", Json.Named("rows", new object[] { Json.Named("text", new string('x', ModsHost.ViewBytes)) })));
            Expect((await Viewed(3)).Str("problem") == "Too long to show here" && HeardOf("refused", said => true) == 1, "a view that is too long to be replaced, and the mod to hear it");
            var brackets = new string('<', ModsHost.ViewBytes - 100);
            ModSays(Json.Message("show", "with", Json.Named("sheet", "a"), "view", Json.Named("rows", new object[] { Json.Named("text", brackets) })));
            Expect(Rows(await Viewed(3)) == brackets, "a view at the limit to fit on a line, whatever is in it");

            var both = Json.Named("say", new object[0], "answer", Json.Named("say", "Cut", "close", true));
            Expect(Json.Sorted((await Answered(Press(both)))["value"]) == Json.Sorted(both["answer"]), "an answer to come back as the mod gave it");
            Expect((await Answered(Press(Json.Named("long", 1100000)))).Str("error") == "Too long to show here", "an answer that does not fit on a line to say so");
            foreach (var wrong in new[] { Tuple.Create(Workshop.Id, "burn", "Update Duet on your PC to do this"), Tuple.Create("elsewhere", "press", (string)null), Tuple.Create("nobody", "press", (string)null) })
            {
                fakeSession.Write(Json.Message("modAsk", "request", ++modAsks, "mod", wrong.Item1, "what", wrong.Item2, "with", Json.Named("x", 1)));
                var refused = (await Answered(modAsks)).Str("error");
                Expect(!string.IsNullOrEmpty(refused) && (wrong.Item3 == null || refused == wrong.Item3), wrong.Item1 + " " + wrong.Item2 + " to be refused, got " + refused);
            }
            fakeSession.Write(Json.Message("modAsk", "mod", Workshop.Id, "what", "press", "with", Json.Named("answer", "x")));
            await PcSendsNo("modAnswer", 700);

            const string Name = "kept-text-0123456789";
            Expect((await Answered(Press(Json.Named("busy", "hinge"), "text", "Bring oil", "once", Name)))["value"] is Dictionary<string, object> later && later.Str("later") == "The bench is taken", "a kept text to wait while the mod cannot take it");
            Expect((await Answered(Press(Json.Named("busy", "hinge"), "text", "Bring oil", "once", Name))).Str("value") == "Wrote down Bring oil", "the same text with the same name to arrive later");
            Expect((await Answered(Press(Json.Named("busy", "hinge"), "text", "Bring oil", "once", Name))).Str("value") == "Wrote down Bring oil" && HeardOf("press", said => said.Str("text") == "Bring oil") == 2, "a text that arrived never to be sent twice");
            Expect((await Answered(Press(Json.Named("answer", null), "chosen", new[] { "a" }))).Bool("error") == false && HeardOf("press", said => Mod.Texts(said, "chosen").SequenceEqual(new[] { "a" }) && said.Str("on") == "device") == 1, "what was chosen and where to reach the mod");

            var opened = HeardOf("open", said => true);
            Expect(!string.IsNullOrEmpty((await Answered(Press(Json.Named("crash", true)))).Str("error")), "a press that ended the mod to fail");
            await Until("the open sheets to be asked for again when the mod is back", () => HeardOf("open", said => true) == opened + 2, 15);

            fakeSession.Write(Json.Message("modPress", "request", 900, "key", "workshop.sharpen"));
            Dictionary<string, object> pressed = null, lit = null;
            await PcSent("the answer to the key and the key that is on", message =>
            {
                if (message.Str("t") == "modPressed") pressed = message;
                if (message.Str("t") == "mods") lit = message.List("keys").SingleOrDefault(one => one.Bool("on"));
                return pressed != null && lit != null;
            });
            Expect(pressed.Long("request") == 900 && pressed.Bool("ok") && pressed.Str("text") == "The tools are sharp", "the key to work, got " + Json.Write(pressed));
            Expect(lit.Str("title") == "Blunt again", "the title of a key that is on, got " + Json.Write(lit));

            PhoneShows(false, false);
            await Until("the mod to hear that nothing is shown", () => Workshop.Heard().Last(said => said.Str("t") == "shown") is Dictionary<string, object> last && !Mod.Texts(last, "widgets").Any() && !Mod.Texts(last, "keys").Any() && !((object[])last["open"]).Any(), 20);
            ModSays(Json.Message("show", "widget", "jobs", "view", Json.Named("title", "Unseen")));
            await PcSendsNo("modView", 1200);

            link.LimitFeatures(true);
            try
            {
                PhoneShows(false, false, Shown(8, "jobs"));
                await Viewed(8);
            }
            finally
            {
                link.LimitFeatures(false);
                link.Settings.FeaturesChanged = 0;
            }

            await NewSession(true);
            Expect((await PcSent("the keys for Duet 3.0", message => message.Str("t") == "mods")).List("keys").Any(one => one.Str("id") == "workshop.sharpen"), "Duet 3.0 on the phone to keep its keys");
            PopupsOn(PopupKind.Errors);
            var window = new MainWindow(link, features);
            try
            {
                Navigate(window, "Mods");
                Click(OnCard(Card(window, "Workshop"), "Act"));
                Expect(OnPage<System.Windows.UIElement>(window, "OlderPhone").Visibility == System.Windows.Visibility.Visible, "the mod's page to say that the phone needs a newer Duet");
            }
            finally
            {
                window.Close();
            }
            ModSays(Json.Message("show", "widget", "jobs", "view", Json.Named("title", "Unseen")), Json.Message("asking", "asking", new object[] { Json.Named("id", "ring", "title", "Ring") }));
            var until = DateTime.UtcNow.AddSeconds(2);
            while (DateTime.UtcNow < until)
            {
                try
                {
                    var message = await fakeSession.ReadAsync(1);
                    Expect(!new[] { "modView", "modNotices", "modNotify" }.Contains(message.Str("t")), "nothing for Duet 3.0 that it does not know, got " + Json.Write(message));
                }
                catch (TimeoutException) when (fakeSession.EndReason == null)
                {
                }
            }
            ModSays(Json.Message("asking", "asking", new object[0]));
        }

        async Task<Dictionary<string, object>[]> Waiting(string what, Func<Dictionary<string, object>[], bool> matches)
        {
            var parts = new List<Dictionary<string, object>>();
            Dictionary<string, object>[] all = null;
            await PcSent(what, message =>
            {
                if (message.Str("t") != "modNotices") return false;
                parts.AddRange(message.List("notices"));
                if (message.Bool("more")) return false;
                all = parts.ToArray();
                parts.Clear();
                return matches(all);
            });
            return all;
        }

        async Task FakeModsNotices()
        {
            await WorkshopOn();
            await NewSession();
            var idle = PcInput.Idle;
            var locked = link.DesktopLocked;
            long Ago(int seconds) => DateTimeOffset.UtcNow.AddSeconds(-seconds).ToUnixTimeMilliseconds();
            Func<Dictionary<string, object>[], bool> Are(params string[] ids) => waiting => waiting.Select(notice => notice.Str("id")).SequenceEqual(ids);
            void Asks(params object[] waiting) => ModSays(Json.Message("asking", "asking", waiting));
            var plain = Json.Named("id", "ring", "title", "The chair is done", "text", "Look at it", "about", "job/a", "buttons", new object[] { Json.Named("title", "Take it", "press", Json.Named("take", "a")) });
            try
            {
                link.SetDesktopState(false, false);
                PcInput.Idle = () => TimeSpan.Zero;
                PhoneShows(false, true);
                await Waiting("no notices at first", Are());
                Expect(Workshop.Heard().Last(said => said.Str("t") == "shown").Bool("banners"), "the mod to hear that a notice reaches the person");

                Asks(plain, Json.Named("id", "away", "title", "Away", "away", true), Json.Named("id", "now", "title", "Now", "away", true, "at", Ago(60)), Json.Named("id", "seen", "title", "Seen", "away", true, "at", Ago(600)));
                var first = (await Waiting("only what a person at the PC gets", Are("ring"))).Single();
                Expect(first.Str("mod") == Workshop.Id && Json.Sorted(first["buttons"]) == Json.Sorted(plain["buttons"]) && first.Str("about") == "job/a", "the notice to come as the mod wrote it, got " + Json.Write(first));
                PcInput.Idle = () => TimeSpan.FromMinutes(3);
                await Waiting("the notices for a person who left, without what they saw", Are("ring", "away", "now"));
                PcInput.Idle = () => TimeSpan.Zero;
                await Waiting("the notices taken back when the person is at the PC again", Are("ring"));
                link.SetDesktopState(true, false);
                await Waiting("the notices while the PC is locked", Are("ring", "away"));
                link.SetDesktopState(false, false);
                await Waiting("the notices once it is unlocked", Are("ring"));

                Asks(Json.Named("id", "soon", "title", "Soon over", "until", DateTimeOffset.UtcNow.AddSeconds(3).ToUnixTimeMilliseconds()));
                await Waiting("a notice with an end", Are("soon"));
                await Waiting("the notice to end by itself", Are());

                Asks(Enumerable.Range(0, 30).Select(number => (object)Json.Named("id", "n" + number, "title", "Notice " + number, "text", new string('x', 20000))).Concat(new object[] { Json.Named("id", "long", "text", new string('x', ModsHost.ViewBytes)) }).ToArray());
                var many = await Waiting("many notices in parts, without the one that is too long", waiting => waiting.Length > 0);
                Expect(many.Length == 30, "all thirty notices, got " + many.Length);

                PhoneShows(false, false);
                Asks(plain);
                await PcSendsNo("modNotices", 1200);
                PhoneShows(false, true);
                await Waiting("the notices when they are shown again", Are("ring"));
                await SwitchMod(Workshop.Id, false);
                await Waiting("no notices of a mod that is off", Are());
            }
            finally
            {
                PcInput.Idle = idle;
                link.SetDesktopState(locked, false);
            }
        }

        async Task<Dictionary<string, object>> ModDoes(string act, params object[] fields)
        {
            var id = 5000 + ++modAsks;
            ModSays(Json.Message("do", "id", id, "do", Json.Named("act", act, fields)));
            Dictionary<string, object> answer = null;
            await Until("the answer to " + act, () => (answer = Workshop.Heard().Find(said => said.Str("t") == "answer" && said.Long("id") == id)) != null, 10);
            return answer;
        }

        async Task FakeModsActs()
        {
            await WorkshopOn();
            await NewSession();
            PhoneShows(false, true);
            Dictionary<string, object> Topic(string name) => Workshop.Heard().FindLast(said => said.Str("t") == "topic" && said.Str("topic") == name)?["value"] as Dictionary<string, object>;
            fakeSession.Write(Json.Message("battery", "level", 64, "charging", true));
            await Until("the battery", () => Of<BatteryFeature>().Level == 64, 5);
            ModSays(Json.Message("watch", "topics", Json.Named("phone", 1000, "media", 1000, "pc-screen", 1000)));
            await Until("the phone as a topic", () => Topic("phone") != null && Topic("pc-screen") != null, 5);
            var about = Topic("phone");
            Expect(about.Str("name") == "Fake phone" && about.Bool("connected") && about.Str("over") == "wifi" && about.Int("battery") == 64 && about.Bool("charging") && !Topic("pc-screen").Bool("viewing"), "what the phone is like, got " + Json.Write(about));
            fakeSession.Write(Json.Message("battery", "level", 63, "charging", true));
            await Until("the mod to hear of a change", () => Topic("phone").Int("battery") == 63, 5);
            fakeSession.Write(Json.Message("nowPlaying", "app", "Tunes", "title", "Bench song", "artist", "The Hinges", "playing", true));
            await Until("what plays on the phone", () => Topic("media")?.Str("title") == "Bench song" && Topic("media").Bool("playing"), 5);
            fakeSession.Write(Json.Message("nowPlaying"));
            ModSays(Json.Message("read", "id", 71, "topics", new[] { "phone" }, "fresh", true));
            await Until("a topic read once", () => Workshop.Heard().Any(said => said.Str("t") == "answer" && said.Long("id") == 71 && Json.Write(said["value"]).Contains("\"battery\":63")), 5);

            var mark = toasts.Count;
            Expect(!(await ModDoes("notify", "title", "The chair is done", "text", "Look at it")).ContainsKey("error") && toasts.Skip(mark).Single().Item1 == "The chair is done", "a pop-up the person agreed to, also when Duet's own are off");
            var opened = linkOpener.Opened.Count;
            Expect(!(await ModDoes("open", "link", "https://example.com/bench")).ContainsKey("error") && linkOpener.Opened.Last() == "https://example.com/bench", "a page to open");
            Expect((await ModDoes("open", "link", "file:///C:/Windows")).Str("error") != null && linkOpener.Opened.Count == opened + 1, "anything but https not to open");
            Expect(!(await ModDoes("open", "link", "http://localhost:3004/bench")).ContainsKey("error") && linkOpener.Opened.Last() == "http://localhost:3004/bench", "a page of this PC to open");
            Expect((await ModDoes("open", "link", "http://example.com/bench")).Str("error") != null && linkOpener.Opened.Count == opened + 2, "a plain page of another computer not to open");
            Expect((await ModDoes("terminal.run", "folder", Path.Combine(Workshop.Shared, "nowhere"), "run", new[] { "cmd.exe" })).Str("error")?.StartsWith("There is no folder") == true, "a command in a folder that is not there to be refused");
            Expect(Of<ModsFeature>().Can("terminal.run").Single() == "run commands in a terminal", "words for running commands before a mod is added");
            ModSays(Json.Message("do", "id", 9001, "do", Json.Named("act", "phone.notify", "title", "Ring", "text", "Come down")));
            var notified = await PcSent("a notification for the phone", message => message.Str("t") == "modNotify");
            Expect(notified.Str("mod") == Workshop.Id && notified.Str("title") == "Ring" && notified.Str("text") == "Come down", "the notification for the phone, got " + Json.Write(notified));
            ModSays(Json.Message("do", "id", 9002, "do", Json.Named("act", "phone.ring")));
            await PcSent("the phone to ring", message => message.Str("t") == "ring");
            ModSays(Json.Message("do", "id", 9003, "do", Json.Named("act", "phone.clip", "text", "Hinge oil")));
            Expect((await PcSent("a text for the phone's clipboard", message => message.Str("t") == "clipboard")).Str("text") == "Hinge oil", "the text for the clipboard");
            Of<ClipboardFeature>().ClearRecent();

            var plan = Path.Combine(Log.DataDir, "plan.txt");
            File.WriteAllText(plan, "Two legs");
            mark = richToasts.Count;
            ModSays(Json.Message("do", "id", 9004, "do", Json.Named("act", "phone.send", "path", plan)));
            await Until("a question before a file goes to the phone", () => richToasts.Count > mark, 5);
            var question = richToasts.Last();
            Expect(question.Title == "Workshop" && question.Text == "Send plan.txt to Fake phone?" && question.Buttons.Select(button => button.Id).SequenceEqual(new[] { "yes", "no" }), "the question to name the mod, the file and the phone, got " + question.Title + " / " + question.Text);
            Expect((await ModDoes("phone.send", "path", plan)).Str("error") == "The question before this one is still open", "one question at a time");
            await Task.Delay(700);
            Expect(!fake.Knocking, "nothing to go to the phone before the answer");
            question.Activated("yes", null);
            await TakeFilePut("plan.txt", null);
            mark = richToasts.Count;
            ModSays(Json.Message("do", "id", 9005, "do", Json.Named("act", "phone.send", "path", plan)));
            await Until("the second question", () => richToasts.Count > mark, 5);
            richToasts.Last().Activated("no", null);
            await Until("the mod to hear the no", () => Workshop.Heard().Any(said => said.Str("t") == "answer" && said.Long("id") == 9005 && said.Str("error") == "The person said no"), 5);
            Expect((await ModDoes("phone.send", "path", plan + "x")).Str("error") == "There is no such file", "a file that is not there");

            var selected = link.Settings.FeaturesSelected;
            link.Settings.FeaturesSelected = link.Choices.Select(choice => choice.Id).Where(id => id != "ring").ToList();
            link.Settings.FeaturesOnly = true;
            try
            {
                Expect((await ModDoes("phone.ring")).Str("error") == "Find & lock is switched off in Duet", "a feature that is off to stay off for mods");
            }
            finally
            {
                link.Settings.FeaturesOnly = false;
                link.Settings.FeaturesSelected = selected;
            }
            await NewSession(true);
            await Until("the older phone", () => Of<ModsFeature>().PhoneIsOlder, 5);
            Expect((await ModDoes("phone.notify", "title", "Ring")).Str("error") == "Update Duet on the phone to show this there", "an older phone to be named as the reason");
            ModSays(Json.Message("watch", "topics", new Dictionary<string, object>()));
        }

        async Task FakeModsHandover()
        {
            var data = Log.DataDir;
            var shared = Workshop.Shared;
            var older = Path.Combine(data, "duet-3.0");
            Directory.CreateDirectory(older);
            var folders = new[] { @"C:\work\one", @"C:\work\two" };
            File.WriteAllText(Path.Combine(older, "settings.json"), Json.Write(Json.Named("ConnectOver", 1, "CheckForUpdates", false, "BeaconEnabled", true, "BeaconFolders", folders, "Mods", new[] { "helper" })));
            ModsFeature mods = null;
            async Task<Mod> Start(string what, Func<Mod[], bool> matches)
            {
                mods = new ModsFeature(new PhoneLink(dispatcher, awayMapper, new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, 0), port => new string[0]), new ModTopic[0], new ModAct[0]);
                await Until(what, () => mods.Ready && matches(mods.Mods), 30);
                return mods.Mods.SingleOrDefault(mod => mod.Id == "agents");
            }
            try
            {
                Log.DataDir = older;
                Environment.SetEnvironmentVariable("GRAPHITE_MODS", Path.Combine(older, "graphite-mods"));
                helper.Install();
                var agents = await Start("both mods of 3.0.0 to be taken over", all => all.Any(mod => mod.Id == "agents") && all.Any(mod => mod.Id == "helper" && mod.On));
                var saved = File.ReadAllText(Path.Combine(older, "settings.json"));
                Expect(!saved.Contains("Beacon") && !saved.Contains("\"Mods\"") && saved.Contains("\"ConnectOver\":1"), "the old settings to be gone and the others to stay, got " + saved);
                if (agentsMod == null) Expect(agents.State == "starting" && agents.Coming, "the Agents mod to be waited for without a catalogue, got " + agents.State + " " + agents.Words);
                else
                {
                    await Until("the Agents mod to be there and on without a question", () => (agents = mods.Mods.Single(mod => mod.Id == "agents")).On && !agents.Coming && agents.State != "starting", 30);
                    Expect(agents.Source == "graphite", "the Agents mod from the catalogue, got " + agents.Source);
                    var settings = Json.Read(File.ReadAllText(Path.Combine(older, "graphite-mods", ".settings", "graphite", "agents.json")));
                    Expect(settings.Bool("finished"), "the notifications about finished agents to stay on, got " + Json.Write(settings));
                }
                mods.Shutdown();
                await Start("the mods to stay on at the next start", all => all.Any(mod => mod.Id == "helper" && mod.On) && all.Any(mod => mod.Id == "agents"));
                if (agentsMod != null)
                {
                    var removed = await mods.Remove(mods.Mods.Single(mod => mod.Id == "agents"), true);
                    Expect(removed.Error == null, "the Agents mod to be removed, got " + removed.Error);
                    mods.Shutdown();
                    await Start("a mod that was removed not to come back", all => all.Any(mod => mod.Id == "helper") && all.All(mod => mod.Id != "agents"));
                }
                mods.Shutdown();

                Directory.Delete(Path.Combine(older, "graphite-mods"), true);
                File.WriteAllText(Path.Combine(older, "settings.json"), Json.Write(Json.Named("BeaconEnabled", true, "BeaconFolders", folders, "Mods", new string[0], "FeaturesOnly", true, "FeaturesSelected", new[] { "audio" })));
                await Start("a start without agents", all => true);
                await Until("the old settings to go", () => !File.ReadAllText(Path.Combine(older, "settings.json")).Contains("Beacon"), 5);
                Expect(mods.Mods.All(mod => mod.Id != "agents" && !mod.On), "agents that were not among the selected features to stay out");
            }
            finally
            {
                mods?.Shutdown();
                Log.DataDir = data;
                Environment.SetEnvironmentVariable("GRAPHITE_MODS", shared);
            }
        }
    }
}