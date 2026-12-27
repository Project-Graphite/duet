using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace Duet.E2E
{
    sealed partial class Harness
    {
        async Task PhoneTab(string name)
        {
            var tab = await phone.WaitForAsync("the tab " + name, node => node.Text == name && node.Y > 2100, 15);
            await phone.ShellAsync("input tap " + tab.X + " " + tab.Y);
        }

        async Task PhoneWrites(string box, string words)
        {
            await phone.TapAsync(box);
            await phone.ShellAsync("input text " + words.Replace(" ", "%s"));
        }

        async Task PhoneScrolls(string what, Func<UiNode, bool> match, bool up = false)
        {
            for (var swipe = 0; swipe < 14 && !(await phone.ScreenAsync()).Any(match); swipe++) await phone.ShellAsync(up ? "input swipe 540 700 540 1900 120" : "input swipe 540 1700 540 900 200");
            await phone.WaitForAsync(what, match, 5);
        }

        async Task PhoneShowsNoMore(string what, string text) => await phone.WaitUntilGoneAsync(what, node => node.Text == text, 15);

        static int Pressed(Dictionary<string, object> with, Func<Dictionary<string, object>, bool> matches = null) => HeardOf("press", said => Json.Sorted(said["with"]) == Json.Sorted(with) && (matches == null || matches(said)));

        async Task<string[]> PhoneNotices(string mod) => (await phone.ShellAsync("cmd notification list")).Split('\n')
            .Select(line => Regex.Match(line, @"\|1\|[^|]*ModsFeature/" + Regex.Escape(link.PcId + "/" + mod) + @"/([^|]+)\|")).Where(found => found.Success).Select(found => found.Groups[1].Value).ToArray();

        async Task NoticesAre(string what, string mod, Func<string[], bool> matches)
        {
            string[] there = null;
            for (var deadline = DateTime.UtcNow.AddSeconds(15); !matches(there = await PhoneNotices(mod)); await Task.Delay(500))
                Expect(DateTime.UtcNow < deadline, what + ", the phone has " + string.Join(", ", there));
        }

        async Task FromTheShade(string notice, Func<Task> act)
        {
            await phone.ShellAsync("cmd statusbar expand-notifications");
            try
            {
                var title = await phone.WaitForAsync("the notification " + notice, node => node.Text.StartsWith(notice), 10);
                for (var folds = 0; folds < 2; folds++)
                {
                    await Task.Delay(700);
                    var screen = await phone.ScreenAsync();
                    title = screen.First(node => node.Text.StartsWith(notice));
                    var folded = screen.Where(node => node.Text == "Expand" && Math.Abs(node.Y - title.Y) < 200).OrderBy(node => Math.Abs(node.Y - title.Y)).FirstOrDefault();
                    if (folded != null) await phone.ShellAsync("input tap " + folded.X + " " + folded.Y);
                }
                await act();
            }
            finally
            {
                await phone.ShellAsync("cmd statusbar collapse");
            }
        }

        static object[] EveryRow() => new object[]
        {
            Json.Named("id", "head", "head", "Today", "note", "2 of 3"),
            Json.Named("id", "a", "title", "Mend the chair", "sub", "Two legs", "icon", "bolt", "tone", "accent", "at", DateTimeOffset.UtcNow.AddMinutes(-5).ToUnixTimeMilliseconds(), "open", Json.Named("sheet", "a")),
            Json.Named("id", "b", "title", "Paint the door", "sub", "Second coat", "value", "Half done", "bar", .5, "mark", .8),
            Json.Named("id", "c", "title", "Sand the table", "icon", "no-such-icon", "glitter", true, "buttons", new object[] { Json.Named("title", "Take it", "press", Json.Named("take", "c")) }),
            Json.Named("id", "from-the-future", "hologram", "A row nobody knows"),
            Json.Named("id", "steps", "title", "3 notes", "sub", "Glue first", "tone", "muted", "here", true, "open", Json.Named("sheet", "b")),
            Json.Named("id", "numbers", "numbers", new object[] { Json.Named("name", "Open", "value", "3"), Json.Named("name", "Finished", "value", "12"), Json.Named("name", "This week", "value", "4 h") }),
            Json.Named("id", "bars", "bars", new object[] { Json.Named("name", "Wood", "value", 30, "said", "30 kg"), Json.Named("name", "Varnish", "value", 12, "said", "12 l") }),
            Json.Named("id", "markdown", "as", "markdown", "text", "**Cause:** the `hinge` was dry.\n\n- Oil it\n- Close it"),
            Json.Named("id", "code", "as", "code", "text", "saw --length 40"),
            Json.Named("id", "diff", "as", "diff", "text", "-one coat\n+two coats"),
            Json.Named("id", "quiet", "as", "quiet", "text", "Mind your fingers"),
            Json.Named("id", "colour", "choose", Json.Named("id", "colour", "from", new object[] { Json.Named("id", "red", "title", "Red"), Json.Named("id", "blue", "title", "Blue") })),
            Json.Named("id", "paint", "title", "Paint it?", "buttons", new object[]
            {
                Json.Named("title", "Paint", "strong", true, "press", Json.Named("paint", true)),
                Json.Named("title", "Burn", "danger", true, "confirm", "Burn the chair?", "press", Json.Named("burn", true))
            }),
            Json.Named("id", "end", "title", "Clear the bench", "buttons", new object[] { Json.Named("title", "Clear", "hold", true, "press", Json.Named("clear", true)) })
        };

        async Task PhoneModsPage()
        {
            await PhoneHome();
            Expect(!(await phone.ScreenAsync()).Any(node => new[] { "Jobs", "Next", "Mods", "Workshop" }.Contains(node.Text)), "no tab and no mention of mods while none is on");
            await WorkshopOn();
            await phone.WaitForAsync("the widget of the mod on Home", node => node.Text == "Mend the chair", 15);
            await SnapshotPhone("mod-home");
            await PhoneTab("Jobs");
            await phone.WaitForAsync("the page of the mod", node => node.Text == "Half done", 10);

            ModSays(Json.Message("show", "widget", "jobs", "view", Json.Named("title", "Jobs", "note", "Two left", "rows", EveryRow())));
            await phone.WaitForAsync("a page that changes by itself", node => node.Text == "Today", 10);
            var shown = await phone.ScreenAsync();
            Expect(new[] { "Two left", "2 of 3", "Two legs", "Second coat", "Sand the table", "3 notes" }.All(text => shown.Any(node => node.Text == text)) && shown.Any(node => Regex.IsMatch(node.Text, "^[45] min$")) && !shown.Any(node => node.Text.Contains("nobody knows")), "every row it knows and nothing of the one it does not, got " + string.Join(" | ", shown.Select(node => node.Text)));
            await SnapshotPhone("mod-rows");
            await phone.TapAsync("3 notes");
            await phone.WaitForAsync("the line to unfold where it stands", node => node.Text == "Cut the board", 10);
            await phone.TapAsync("3 notes");
            await PhoneShowsNoMore("the rows of a line that was closed again", "Cut the board");
            await phone.TapAsync("Take it");
            await Until("the button to reach the mod", () => Pressed(Json.Named("take", "c"), said => said.Str("on") == "device") == 1, 10);
            await PhoneScrolls("the end of the page", node => node.Text == "Clear");
            shown = await phone.ScreenAsync();
            Expect(shown.Any(node => node.Text.StartsWith("Cause: the hinge")) && shown.Any(node => node.Text == "Oil it") && shown.Any(node => node.Text == "saw --length 40") && shown.Any(node => node.Text.Contains("+two coats")) && !shown.Any(node => node.Text.Contains("**")), "Markdown, code and changes, got " + string.Join(" | ", shown.Select(node => node.Text)));
            await phone.TapAsync("Blue");
            await phone.TapAsync("Burn");
            await phone.WaitForAsync("a question before the button does it", node => node.Text == "Burn the chair?", 10);
            await phone.TapAsync("Cancel");
            Expect(Pressed(Json.Named("burn", true)) == 0, "nothing to happen without a yes");
            await phone.TapAsync("Paint");
            await Until("the choice to reach the mod with the button", () => Pressed(Json.Named("paint", true), said => Json.Write(said["chosen"]) == "{\"colour\":[\"blue\"]}") == 1, 10);
            await phone.TapAsync("Clear");
            await Task.Delay(1000);
            Expect(Pressed(Json.Named("clear", true)) == 0, "a button to hold not to work with a tap");
            var clear = await phone.WaitForAsync("the button to hold", node => node.Text == "Clear", 5);
            await phone.ShellAsync("input swipe " + clear.X + " " + clear.Y + " " + clear.X + " " + clear.Y + " 1200");
            await Until("the held button to reach the mod", () => Pressed(Json.Named("clear", true)) == 1, 10);
            await SnapshotPhone("mod-rows-end");

            await PhoneScrolls("the top of the page", node => node.Text == "Mend the chair", up: true);
            await phone.TapAsync("Mend the chair");
            await phone.WaitForAsync("the sheet", node => node.Text == "Oil the hinge", 10);
            var opened = HeardOf("open", said => true);
            Dictionary<string, object> Note(string busy, string second) => Json.Message("show", "with", Json.Named("sheet", "a"), "view", Json.Named("title", "Sheet a", "about", "job/a", "rows", new object[]
            {
                Json.Named("id", "said", "text", second, "from", "other"),
                Json.Named("id", "close", "title", "Put it away", "buttons", new object[] { Json.Named("title", "Away", "press", Json.Named("answer", Json.Named("say", "It is on the shelf", "close", true))) }),
                Json.Named("id", "note", "write", Json.Named("hint", "Note for the bench", "send", "Pin", "press", Json.Named("busy", busy)), "keep", true, "most", 200, "about", "job/a")
            }));
            ModSays(Note("hinge", "The hinge squeaks"));
            await PhoneWrites("Note for the bench", "Bring oil");
            await phone.TapAsync("Pin");
            await phone.WaitForAsync("why the note waits, in the mod's own words", node => node.Text == "The bench is taken", 10);
            await SnapshotPhone("mod-kept");
            await Task.Delay(5000);
            ModSays(Note("glue", "The hinge is free"));
            await Until("the note to be sent again with the same name", () => HeardOf("press", said => said.Str("text") == "Bring oil") == 2 && Workshop.Heard().Where(said => said.Str("text") == "Bring oil").Select(said => said.Str("once")).Distinct().Count() == 1, 15);
            await PhoneShowsNoMore("a note that arrived", "The bench is taken");
            await Until("the phone to ask for the sheet again when it does not show the note that arrived", () => HeardOf("open", said => true) == opened + 1, 10);
            ModSays(Note("glue", "The hinge is quiet"));
            await phone.WaitForAsync("the sheet again", node => node.Text == "The hinge is quiet", 10);
            await PhoneWrites("Note for the bench", "Bring glue");
            await phone.TapAsync("Pin");
            await phone.TapAsync("Discard");
            await PhoneShowsNoMore("a note that was taken back", "Bring glue");
            await Task.Delay(5000);
            ModSays(Note("glue", "The glue is dry"));
            await phone.WaitForAsync("the next view", node => node.Text == "The glue is dry", 10);
            await Task.Delay(1500);
            Expect(HeardOf("press", said => said.Str("text") == "Bring glue") == 1, "a note that was taken back not to be sent again");
            await phone.ShellAsync("input keyevent KEYCODE_BACK");
            await phone.TapAsync("Away");
            await phone.WaitForAsync("the page again after the mod closed the sheet", node => node.Text == "Today", 10);

            _ = AskWorkshop(Json.Named("crash", true));
            await Until("the mod to start again", () => HeardOf("shown", said => Mod.Texts(said, "widgets").Contains("jobs")) > 1 && Of<ModsFeature>().Mods.Single(mod => mod.Id == Workshop.Id).State == "ready", 20);
            await phone.WaitForAsync("the page after the mod started again", node => node.Text == "Half done", 15);

            await Task.Delay(TimeSpan.FromSeconds(31));
            link.Disconnect();
            await phone.WaitForAsync("that this is the last state", node => node.Text.StartsWith("Your PC isn't connected. This is what it last showed"), 10);
            await phone.ShellAsync("am force-stop " + Phone.Package);
            await phone.LaunchAsync();
            await PhoneTab("Jobs");
            await phone.WaitForAsync("the last view after a restart without the PC", node => node.Text == "Half done", 10);
            await SnapshotPhone("mod-away");
            link.Reconnect();
            await phone.WaitUntilGoneAsync("the mark once the PC is there", node => node.Text.StartsWith("Your PC isn't connected"), 40);

            await SwitchMod(Workshop.Id, false);
            await phone.WaitUntilGoneAsync("the tab of a mod that is off", node => node.Text == "Jobs", 15);
            await PhoneHome();
            Expect(!(await phone.ScreenAsync()).Any(node => new[] { "Jobs", "Next", "Mend the chair" }.Contains(node.Text)), "Home without anything of a mod that is off");
        }

        async Task PhoneModsNotices()
        {
            await PhoneHome();
            await WorkshopOn();
            var idle = PcInput.Idle;
            var locked = link.DesktopLocked;
            void Asks(params object[] waiting) => ModSays(Json.Message("asking", "asking", waiting));
            var plain = Json.Named("id", "ring", "title", "The chair is done", "text", "Look at it", "icon", "check", "about", "job/a", "open", Json.Named("sheet", "a"), "buttons", new object[] { Json.Named("title", "Take it", "press", Json.Named("take", "a")) });
            var asks = Json.Named("id", "asks", "title", "Which colour?", "quiet", true, "buttons", new object[] { Json.Named("title", "Say it", "press", Json.Named("colour", true), "write", Json.Named("hint", "Colour")), Json.Named("title", "Never", "press", Json.Named("never", true), "confirm", "Never?") });
            try
            {
                link.SetDesktopState(false, false);
                PcInput.Idle = () => TimeSpan.Zero;
                await phone.ShellAsync("input keyevent KEYCODE_HOME");
                Asks(plain, asks, Json.Named("id", "away", "title", "Only when away", "away", true));
                await NoticesAre("the two notices for a person at the PC", Workshop.Id, there => there.OrderBy(id => id).SequenceEqual(new[] { "asks", "ring" }));
                PcInput.Idle = () => TimeSpan.FromMinutes(3);
                await NoticesAre("the third once nobody is at the PC", Workshop.Id, there => there.Length == 3);
                await phone.ShellAsync("cmd statusbar expand-notifications");
                await Task.Delay(1500);
                await SnapshotPhone("mod-notices");
                await phone.ShellAsync("cmd statusbar collapse");
                Asks(asks);
                await NoticesAre("the notices taken back once they are answered", Workshop.Id, there => there.SequenceEqual(new[] { "asks" }));
                await FromTheShade("Which colour?", async () =>
                {
                    Expect(!(await phone.ScreenAsync()).Any(node => node.Text == "Never"), "a button that asks first not to be in a notification");
                    await phone.TapAsync("Say it");
                    await phone.ShellAsync("input text Blue");
                    await phone.TapAsync("Send");
                    await Until("the typed reply to reach the mod", () => Pressed(Json.Named("colour", true), said => said.Str("text") == "Blue") == 1, 10);
                });
                await NoticesAre("an answered notice to go", Workshop.Id, there => there.Length == 0);

                Asks(plain);
                await NoticesAre("the first notice again", Workshop.Id, there => there.Length == 1);
                await phone.LaunchAsync();
                await PhoneTab("Jobs");
                await phone.TapAsync("Mend the chair");
                await NoticesAre("no notice about what is on the screen", Workshop.Id, there => there.Length == 0);
                await phone.ShellAsync("input keyevent KEYCODE_BACK");
                await NoticesAre("the notice again once it is off the screen", Workshop.Id, there => there.Length == 1);
                await phone.ShellAsync("input keyevent KEYCODE_HOME");
                await FromTheShade("The chair is done", () => phone.TapAsync("The chair is done"));
                await phone.WaitForAsync("the sheet the notice is about", node => node.Text == "Oil the hinge", 15);
                await phone.ShellAsync("input keyevent KEYCODE_HOME");

                Asks(Json.Named("id", "soon", "title", "Soon over", "until", DateTimeOffset.UtcNow.AddSeconds(8).ToUnixTimeMilliseconds()));
                await NoticesAre("a notice with an end", Workshop.Id, there => there.SequenceEqual(new[] { "soon" }));
                await NoticesAre("the notice to end by itself", Workshop.Id, there => there.Length == 0);

                Asks(plain);
                await NoticesAre("a notice with a button", Workshop.Id, there => there.Length == 1);
                await FromTheShade("The chair is done", async () =>
                {
                    await phone.TapAsync("Take it");
                    await Until("the button of the notification to reach the mod", () => Pressed(Json.Named("take", "a")) == 1, 10);
                });
                Asks();
                await Task.Delay(1500);
                Asks(plain);
                await NoticesAre("the same notice asked for anew", Workshop.Id, there => there.Length == 1);
                await PhoneHome();
                await phone.TapAsync("Settings");
                await phone.SetToggleAsync("Notify me about Workshop", false);
                await NoticesAre("no notices of a mod that may not notify", Workshop.Id, there => there.Length == 0);
                await Until("the mod to hear that its notices reach nobody", () => !Workshop.Heard().Last(said => said.Str("t") == "shown").Bool("banners"), 10);
                await phone.SetToggleAsync("Notify me about Workshop", true);
                await NoticesAre("the notice again when it may", Workshop.Id, there => there.Length == 1);
                await SnapshotPhone("mod-settings");
                link.Disconnect();
                await NoticesAre("a notice whose button needs the PC to go with it", Workshop.Id, there => there.Length == 0);
                link.Reconnect();
                await NoticesAre("the notice when the PC is back", Workshop.Id, there => there.Length == 1);
                ModSays(Json.Message("do", "id", 9101, "do", Json.Named("act", "phone.notify", "title", "Come down", "text", "Dinner")));
                for (var deadline = DateTime.UtcNow.AddSeconds(10); !(await phone.ShellAsync("cmd notification list")).Contains("|3|"); await Task.Delay(500)) Expect(DateTime.UtcNow < deadline, "a notification the mod shows once");
                await SwitchMod(Workshop.Id, false);
                await NoticesAre("no notices of a mod that is off", Workshop.Id, there => there.Length == 0);
            }
            finally
            {
                Asks();
                PcInput.Idle = idle;
                link.SetDesktopState(locked, false);
                await phone.ShellAsync("cmd statusbar collapse");
            }
        }

        static string ClaudeLine(string type, object content, DateTime at) => Json.Write(new Dictionary<string, object>
        {
            ["type"] = type, ["isSidechain"] = false, ["isMeta"] = false, ["timestamp"] = at.ToString("yyyy-MM-ddTHH:mm:ss.fffZ"),
            ["message"] = Json.Named("role", type, "content", content)
        }) + "\n";

        static object[] ClaudePart(string type, params object[] fields) => new object[] { Json.Named("type", type, fields) };

        static string Claimed(string text, DateTime at) => ClaudeLine("assistant", ClaudePart("text", "text", text), at);

        static Dictionary<string, object> AgentsState(string folder, string transcript, string state, params object[] pending) => Json.Named("sessions", new object[]
        {
            new Dictionary<string, object> { ["session_id"] = "s1", ["provider"] = "claude", ["state"] = state, ["display_title"] = "Fix the build", ["project"] = "duet", ["can_wake"] = true, ["cwd"] = folder, ["transcript_path"] = transcript, ["attended"] = true, ["last_event_ms"] = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() }
        }, "pending", pending);

        async Task AgentsOn()
        {
            Expect(agentsMod != null, NeedsMods);
            var feature = Of<ModsFeature>();
            await LookForMods();
            if (feature.Mods.All(mod => mod.Id != "agents")) Expect((await feature.Get(feature.Offers.Single(offer => offer.Id == "agents"), false)).Error == null, "the Agents mod to be added");
            await SwitchMod("agents", true);
            Expect((await feature.Fill(feature.Mods.Single(mod => mod.Id == "agents"), Json.Named("finished", true))).Error == null, "the Agents mod to tell when an agent finishes");
            await ModIs("agents", "ready", 20);
        }

        static Dictionary<string, object> LatticeState(string folder, params object[] sessions) => Json.Named("takes", new object[] { "text", "say", "interrupt" }, "sessions", sessions, "folders", new object[] { folder }, "agents", new object[] { "claude", "codex", "antigravity" },
            "limits", new object[] { Json.Named("name", "Claude Code", "windows", new object[] { Json.Named("name", "5 hours", "used", 62, "resets", DateTimeOffset.UtcNow.AddMinutes(90).ToUnixTimeMilliseconds()), Json.Named("name", "Week", "used", 91, "resets", null) }) });

        async Task PhoneModsAgents()
        {
            var work = Path.GetFullPath(Path.Combine(Log.DataDir, "phone-agents"));
            Directory.CreateDirectory(work);
            var transcript = Path.Combine(work, "s1.jsonl");
            var asked = DateTime.UtcNow.AddMinutes(-9);
            File.WriteAllText(transcript, string.Concat(Enumerable.Range(1, 45).Select(number => ClaudeLine("user", "Earlier question " + number, asked.AddDays(-1)) + Claimed("Earlier answer " + number, asked.AddDays(-1))))
                + ClaudeLine("user", "The release build fails. Find out why and fix it.", asked)
                + Claimed("I'll look at the build log first.", asked.AddSeconds(20))
                + string.Concat(new[] { "Read the build log", "Find where the icon is used", "Run the build again" }.Select((step, index) => ClaudeLine("assistant", ClaudePart("tool_use", "name", "Bash", "input", Json.Named("description", step)), asked.AddSeconds(40 + index * 20))))
                + Claimed("The build works again.\n\n**Cause:** `Icon.Send` was renamed, but two pages still used the old name.\n\n- Updated both pages\n- Added a check that every icon exists", asked.AddMinutes(4)));
            var idle = PcInput.Idle;
            var locked = link.DesktopLocked;
            var latticeData = Environment.GetEnvironmentVariable("LATTICE_DATA");
            using (var server = new BeaconServer(Environment.GetEnvironmentVariable("BEACON_HOME")))
            using (var lattice = new LatticeServer(latticeData))
            {
                bool Queued(string text) => server.Requests.Any(request => request.Str("op") == "queue_prompt" && request.Str("text") == text && request.Str("session_id") == "s1");
                try
                {
                    link.SetDesktopState(false, false);
                    server.Publish(AgentsState(work, transcript, "idle"));
                    lattice.Publish(LatticeState(work));
                    await AgentsOn();
                    await PhoneHome();
                    await PhoneTab("Agents");
                    await phone.WaitForAsync("the plan limits", node => node.Text == "62%", 15);
                    await SnapshotPhone("agents-list");
                    await phone.TapAsync("Fix the build");
                    await phone.WaitForAsync("the agent's answer", node => node.Text == "The build works again.", 15);
                    var answer = await phone.ScreenAsync();
                    Expect(answer.Any(node => node.Text == "Updated both pages") && answer.Any(node => node.Text.StartsWith("Cause: Icon.Send was renamed")) && !answer.Any(node => node.Text.Contains("**")), "the answer's paragraphs and list with their formatting, got " + string.Join(" | ", answer.Select(node => node.Text)));
                    Expect(answer.Any(node => node.Text == "3 steps"), "the steps between two messages folded into one row");
                    await SnapshotPhone("agents-conversation");
                    await phone.TapAsync("3 steps");
                    await phone.WaitForAsync("the open steps", node => node.Text == "Bash: Find where the icon is used", 10);

                    await PhoneWrites("Message", "Ship it");
                    await phone.TapAsync("Send");
                    await Until("the reply queued in Beacon", () => Queued("Ship it"), 10);
                    await phone.WaitForAsync("the reply in the conversation", node => node.Text == "Sent", 10);
                    File.AppendAllText(transcript, ClaudeLine("user", "Ship it", DateTime.UtcNow));
                    server.Publish(AgentsState(work, transcript, "working"));
                    await PhoneShowsNoMore("the sent mark once the conversation has the message", "Sent");
                    Expect((await phone.ScreenAsync()).Count(node => node.Text == "Ship it") == 1, "the message once, not twice");
                    await SnapshotPhone("agents-working");
                    await phone.ShellAsync("input keyevent KEYCODE_BACK");
                    await PhoneScrolls("the start of the conversation after scrolling up", node => node.Text == "Earlier question 1", up: true);
                    await phone.TapAsync("Go to the latest");
                    await phone.WaitForAsync("the latest message again", node => node.Text == "Ship it", 10);

                    await phone.ShellAsync("input keyevent KEYCODE_HOME");
                    PcInput.Idle = () => TimeSpan.Zero;
                    await Task.Delay(3000);
                    server.Publish(AgentsState(work, transcript, "done"));
                    await Task.Delay(5000);
                    Expect((await PhoneNotices("agents")).Length == 0, "no notification while the PC is in use");
                    PcInput.Idle = () => TimeSpan.FromHours(1);
                    await NoticesAre("a notification that the agent finished", "agents", there => there.Length == 1 && there[0].StartsWith("ended/s1/"));
                    await FromTheShade("Fix the build finished", async () =>
                    {
                        await SnapshotPhone("agents-notification");
                        await phone.TapAsync("Reply");
                        await phone.ShellAsync("input text Notes%stoo");
                        await phone.TapAsync("Send");
                        await Until("the reply typed into the notification", () => Queued("Notes too"), 10);
                    });
                    await NoticesAre("the notification to go with the reply", "agents", there => there.Length == 0);
                    await phone.LaunchAsync();

                    link.Disconnect();
                    await phone.WaitForAsync("the last conversation while the PC is away", node => node.Text.StartsWith("Your PC isn't connected. This is what it last showed"), 10);
                    await PhoneWrites("Message", "Tag it");
                    await phone.TapAsync("Send");
                    await phone.WaitForAsync("the message kept while the PC is away", node => node.Text == "Sends when your PC connects", 10);
                    await SnapshotPhone("agents-offline");
                    link.Reconnect();
                    await Until("the kept message after reconnecting", () => Queued("Tag it"), 40);
                    Expect(server.Requests.Count(request => request.Str("text") == "Tag it") == 1, "the kept message once");

                    await PhoneHome();
                    await PhoneTab("Agents");
                    await phone.TapAsync("New agent");
                    await phone.WaitForAsync("what a new agent needs", node => node.Text == "What should it do?", 10);
                    await phone.TapAsync("Codex");
                    await phone.TapAsync("phone-agents");
                    await PhoneWrites("What should it do?", "Write the notes");
                    await SnapshotPhone("agents-new");
                    await phone.TapAsync("Start");
                    await Until("the new agent to start in its folder", () => lattice.Requests.Any(request => request.Str("op") == "start" && request.Str("agent") == "codex" && request.Str("folder") == work && request.Str("text") == "Write the notes"), 10);
                    await phone.WaitForAsync("the list of agents again", node => node.Text == "Fix the build", 10);
                }
                finally
                {
                    PcInput.Idle = idle;
                    link.SetDesktopState(locked, false);
                    await SwitchMod("agents", false);
                    File.Delete(Path.Combine(latticeData, "endpoint"));
                }
            }
        }

        static Dictionary<string, object> Wants(int id, string kind, params object[] fields) => Json.Named("id", id, new object[] { "session_id", "s1", "kind", kind, "expires_ms", DateTimeOffset.UtcNow.AddMinutes(10).ToUnixTimeMilliseconds() }.Concat(fields).ToArray());

        async Task PhoneModsRequests()
        {
            var work = Path.GetFullPath(Path.Combine(Log.DataDir, "phone-requests"));
            Directory.CreateDirectory(work);
            var idle = PcInput.Idle;
            var locked = link.DesktopLocked;
            using (var server = new BeaconServer(Environment.GetEnvironmentVariable("BEACON_HOME")))
            {
                bool Decided(int id, string decision) => Same(server.Requests.LastOrDefault(request => request.Str("op") == "decide" && request.Long("id") == id)?["decision"], decision);
                try
                {
                    link.SetDesktopState(false, false);
                    PcInput.Idle = () => TimeSpan.Zero;
                    const string Command = "npm run build\nnpm test\nnpm run lint\nnpm run pack\nnpm publish --dry-run";
                    var command = Wants(3, "tool", "tool_name", "Bash", "preview", Command, "tool_input", Json.Named("command", Command));
                    var question = Wants(4, "question", "tool_name", "AskUserQuestion", "preview", "Which way?", "tool_input", Json.Named("questions", new object[] { Json.Named("question", "Which way?", "header", "Way", "multiSelect", false, "options", new object[] { Json.Named("label", "Keep it", "description", "Carry on"), Json.Named("label", "Drop it", "description", "Stop here") }) }));
                    server.Publish(AgentsState(work, null, "needs_permission", command, question));
                    await AgentsOn();
                    await PhoneHome();
                    await phone.WaitForAsync("the request on Home", node => node.Text == "Needs permission: Bash", 15);
                    await SnapshotPhone("agents-home");
                    await PhoneTab("Agents");
                    Expect(!(await phone.WaitForAsync("the command", node => node.Text.StartsWith("npm run build"), 10)).Text.Contains("dry-run"), "only the beginning of a long command");
                    await SnapshotPhone("agents-request");
                    await phone.TapAsync("Show all");
                    await phone.WaitForAsync("the whole command in the same place", node => node.Text.Contains("dry-run"), 10);
                    await phone.TapAsync("Allow");
                    await Until("the yes to reach Beacon", () => Decided(3, "{\"type\":\"allow\"}"), 10);
                    await PhoneShowsNoMore("the request that was answered", "Needs permission: Bash");
                    await phone.TapAsync("Drop it");
                    await phone.TapAsync("Send answer");
                    await Until("the answer to reach Beacon", () => Decided(4, "{\"type\":\"answer\",\"answers\":{\"Which way?\":\"Drop it\"}}"), 10);

                    var plan = Wants(5, "plan", "tool_name", "ExitPlanMode", "preview", "The plan", "plan", "# The plan\n\n1. Move the icons\n2. **Test** every page\n\n" + string.Join("\n", Enumerable.Range(3, 20).Select(step => step + ". Step " + step)));
                    server.Publish(AgentsState(work, null, "needs_plan_approval", plan));
                    await phone.WaitForAsync("the plan", node => node.Text == "Plan to approve", 10);
                    await SnapshotPhone("agents-plan");
                    await phone.TapAsync("Read the whole plan");
                    await PhoneScrolls("the end of the plan", node => node.Text.Contains("Step 22"));
                    await PhoneScrolls("the buttons under it", node => node.Text == "Reject");
                    await phone.TapAsync("Reject");
                    await Until("the no to reach Beacon", () => Decided(5, "{\"type\":\"deny\"}"), 10);

                    await phone.ShellAsync("input keyevent KEYCODE_HOME");
                    await Task.Delay(2500);
                    PcInput.Idle = () => TimeSpan.FromHours(1);
                    command["id"] = 6;
                    question["id"] = 7;
                    server.Publish(AgentsState(work, null, "needs_permission", command, question));
                    await NoticesAre("both requests as notifications", "agents", there => there.Length == 2 && there.All(id => id.StartsWith("request/")));
                    await phone.ShellAsync("cmd statusbar expand-notifications");
                    await Task.Delay(1500);
                    await SnapshotPhone("agents-notifications");
                    await phone.ShellAsync("cmd statusbar collapse");
                    server.Publish(AgentsState(work, null, "needs_permission", command));
                    await NoticesAre("the one that was answered elsewhere to go", "agents", there => there.Length == 1);
                    await FromTheShade("Fix the build: needs permission", async () =>
                    {
                        await phone.TapAsync("Deny");
                        await Until("the no from the notification to reach Beacon", () => Decided(6, "{\"type\":\"deny\"}"), 10);
                    });
                    await NoticesAre("no notification once all is answered", "agents", there => there.Length == 0);
                }
                finally
                {
                    PcInput.Idle = idle;
                    link.SetDesktopState(locked, false);
                    await SwitchMod("agents", false);
                }
            }
        }

        async Task PhoneModsLattice()
        {
            var work = Path.GetFullPath(Path.Combine(Log.DataDir, "phone-lattice"));
            Directory.CreateDirectory(work);
            var latticeData = Environment.GetEnvironmentVariable("LATTICE_DATA");
            Dictionary<string, object> State(string codex) => Json.Named("pending", new object[0], "sessions", new[] { Tuple.Create("codex:c1", "codex", codex, "Add the search"), Tuple.Create("antigravity:a1", "antigravity", "working", "Draw the map") }.Select(session => (object)new Dictionary<string, object>
            {
                ["session_id"] = session.Item1, ["provider"] = session.Item2, ["state"] = session.Item3, ["display_title"] = session.Item4, ["cwd"] = work, ["last_event_ms"] = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()
            }).ToArray());
            using (var server = new BeaconServer(Environment.GetEnvironmentVariable("BEACON_HOME")))
            using (var lattice = new LatticeServer(latticeData))
            {
                try
                {
                    server.Publish(State("working"));
                    lattice.Publish(LatticeState(work, LatticeSession("c1", "terminal")));
                    await AgentsOn();
                    await PhoneHome();
                    await PhoneTab("Agents");
                    await phone.WaitForAsync("the plan limits", node => node.Text == "62%", 15);
                    await SnapshotPhone("lattice-agents");
                    await phone.TapAsync("Draw the map");
                    await phone.WaitForAsync("why this agent takes no message", node => node.Text.StartsWith("To message this agent while it works"), 10);
                    Expect(!(await phone.ScreenAsync()).Any(node => node.Text == "Message"), "no message box for an agent that takes none");
                    await phone.ShellAsync("input keyevent KEYCODE_BACK");
                    await phone.TapAsync("Add the search");

                    await PhoneWrites("Message", "Tests too");
                    await phone.WaitForAsync("when the agent reads it", node => node.Text == "The agent reads it when it finishes this turn", 10);
                    await phone.TapAsync("Send");
                    await Until("the message typed into the agent in Lattice", () => lattice.Requests.Any(request => request.Str("op") == "say" && request.Str("id") == "c1" && request.Str("text") == "Tests too"), 10);
                    await phone.ShellAsync("input keyevent KEYCODE_BACK");
                    await phone.TapAsync("About this session");
                    await phone.WaitForAsync("the tasks of the session", node => node.Text == "Review the queue", 10);
                    await SnapshotPhone("lattice-about");
                    await phone.TapAsync("Show in Lattice on your PC");
                    await Until("the session shown in Lattice", () => lattice.Requests.Any(request => request.Str("op") == "open" && request.Str("id") == "c1" && !request.Bool("resume")), 10);
                    await SnapshotPhone("lattice-conversation");
                    await phone.ShellAsync("input keyevent KEYCODE_BACK");
                    await Task.Delay(1000);
                    Expect((await phone.ScreenAsync()).Count(node => node.Text == "Tests too") == 1, "the message once, not also the one the phone kept");
                    await phone.TapAsync("Stop");
                    await Until("the stop to reach Lattice", () => lattice.Requests.Any(request => request.Str("op") == "interrupt" && request.Str("id") == "c1"), 10);
                    server.Publish(State("done"));
                    await PhoneShowsNoMore("Stop after the agent stopped", "Stop");
                }
                finally
                {
                    await SwitchMod("agents", false);
                    File.Delete(Path.Combine(latticeData, "endpoint"));
                }
            }
        }

        async Task PhoneModsWide()
        {
            var work = Path.GetFullPath(Path.Combine(Log.DataDir, "phone-wide"));
            Directory.CreateDirectory(work);
            var transcript = Path.Combine(work, "s1.jsonl");
            var asked = DateTime.UtcNow.AddMinutes(-9);
            File.WriteAllText(transcript, ClaudeLine("user", "The release build fails. Find out why and fix it.", asked)
                + Claimed("I'll look at the build log first.", asked.AddSeconds(20))
                + ClaudeLine("assistant", ClaudePart("tool_use", "name", "Bash", "input", Json.Named("description", "Read the build log")), asked.AddSeconds(40))
                + Claimed("The build works again.\n\n**Cause:** `Icon.Send` was renamed, but two pages still used the old name.\n\n- Updated both pages\n- Added a check that every icon exists", asked.AddMinutes(4)));
            var idle = PcInput.Idle;
            var locked = link.DesktopLocked;
            var latticeData = Environment.GetEnvironmentVariable("LATTICE_DATA");
            using (var server = new BeaconServer(Environment.GetEnvironmentVariable("BEACON_HOME")))
            using (var lattice = new LatticeServer(latticeData))
            {
                try
                {
                    link.SetDesktopState(false, false);
                    PcInput.Idle = () => TimeSpan.Zero;
                    await phone.ShellAsync("wm size 2000x1200");
                    await phone.ShellAsync("wm density 240");
                    server.Publish(AgentsState(work, transcript, "needs_permission", Wants(3, "tool", "tool_name", "Bash", "preview", "npm publish", "tool_input", Json.Named("command", "npm publish"))));
                    lattice.Publish(LatticeState(work));
                    await AgentsOn();
                    await PhoneHome();
                    await phone.WaitForAsync("the request on Home", node => node.Text == "Needs permission: Bash", 15);
                    await SnapshotPhone("wide-home");
                    await phone.TapAsync("Agents");
                    await phone.WaitForAsync("the plan limits", node => node.Text == "62%", 15);
                    await SnapshotPhone("wide-agents");
                    await phone.TapAsync("Needs permission: Bash");
                    var answer = await phone.WaitForAsync("the agent's answer", node => node.Text == "The build works again.", 15);
                    var request = (await phone.ScreenAsync()).FirstOrDefault(node => node.Text == "Needs you");
                    Expect(request != null && request.X < answer.X, "the list beside the conversation");
                    await SnapshotPhone("wide-conversation");
                    await phone.TapAsync("New agent");
                    var box = await phone.WaitForAsync("what a new agent needs", node => node.Text == "What should it do?", 10);
                    Expect((await phone.ScreenAsync()).Any(node => node.Text == "Needs you" && node.X < box.X), "the list beside a new agent");
                    await SnapshotPhone("wide-new");
                    await phone.ShellAsync("input keyevent KEYCODE_HOME");
                    PcInput.Idle = () => TimeSpan.FromHours(1);
                    await NoticesAre("the request as a notification", "agents", there => there.Length == 1);
                    await FromTheShade("Fix the build: needs permission", () => SnapshotPhone("wide-notification"));
                }
                finally
                {
                    await phone.ShellAsync("wm size reset");
                    await phone.ShellAsync("wm density reset");
                    PcInput.Idle = idle;
                    link.SetDesktopState(locked, false);
                    await SwitchMod("agents", false);
                    File.Delete(Path.Combine(latticeData, "endpoint"));
                }
            }
        }

        async Task PhoneModsLong()
        {
            await PhoneHome();
            await WorkshopOn();
            await PhoneTab("Jobs");
            await phone.WaitForAsync("the page of the mod", node => node.Text == "Half done", 10);
            Dictionary<string, object> Said(int number) =>
                number % 5 == 0 ? Json.Named("id", "r" + number, "text", "Please look at part " + number, "from", "person")
                : number % 5 == 1 ? Json.Named("id", "r" + number, "title", "Read file " + number, "icon", "check", "tone", "muted", "value", "1.2s")
                : number % 5 == 2 ? Json.Named("id", "r" + number, "text", "**Part " + number + "** uses `Icon.Send`, which was renamed.\n\n- Updated both pages\n- Added a check that every icon exists", "as", "markdown", "from", "other")
                : number % 5 == 3 ? Json.Named("id", "r" + number, "text", "-const old = " + number + "\n+const next = " + (number + 1), "as", "diff")
                : Json.Named("id", "r" + number, "text", "Part " + number + " works again.\n\n1. Found the *cause*\n2. Changed **one** line\n\n```\nnpm test -- part-" + number + "\n```", "as", "markdown", "from", "other");
            void Talk(int count) => ModSays(Json.Message("show", "widget", "jobs", "view", Json.Named("title", "Jobs", "rows", Enumerable.Range(1, count).Select(number => (object)Said(number)).ToArray())));
            Talk(500);
            await phone.WaitForAsync("the end of a conversation", node => node.Text == "Please look at part 500", 15);
            async Task Frames(string during, Func<Task> act)
            {
                await phone.ShellAsync("dumpsys gfxinfo " + Phone.Package + " reset");
                await act();
                Console.WriteLine("     " + during + ": " + string.Join(", ", (await phone.ShellAsync("dumpsys gfxinfo " + Phone.Package)).Split('\n').Select(line => line.Trim()).Where(line => Regex.IsMatch(line, "^(Total frames|(50|90|99)th percentile|Number Missed Vsync|Number Slow UI)"))));
            }
            await Frames("scrolling", async () =>
            {
                for (var fling = 0; fling < 24; fling++) await phone.ShellAsync(fling / 8 == 1 ? "input swipe 540 1900 540 700 120" : "input swipe 540 700 540 1900 120");
                await Task.Delay(1000);
            });
            await phone.TapAsync("Go to the latest");
            await phone.WaitForAsync("the end again", node => node.Text == "Please look at part 500", 10);
            await Frames("rows coming in", async () =>
            {
                for (var count = 501; count <= 520; count++)
                {
                    Talk(count);
                    await Task.Delay(600);
                }
            });
            await phone.WaitForAsync("the newest row", node => node.Text == "Please look at part 520", 10);
            await SwitchMod(Workshop.Id, false);
        }
    }
}
