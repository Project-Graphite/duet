using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace Duet.E2E
{
    sealed partial class Harness
    {
        static Dictionary<string, object> BeaconState(bool waiting) => new Dictionary<string, object>
        {
            ["sessions"] = new object[]
            {
                new Dictionary<string, object> { ["session_id"] = "s1", ["provider"] = "claude", ["state"] = waiting ? "needs_permission" : "working", ["display_title"] = "Fix the build", ["project"] = "duet", ["activity"] = "Running tests", ["last_message_preview"] = "All green", ["can_wake"] = true, ["overlays"] = new Dictionary<string, object>() }
            },
            ["ended_count"] = 0,
            ["pending"] = !waiting ? new object[0] : new object[]
            {
                new Dictionary<string, object> { ["id"] = 3, ["session_id"] = "s1", ["tool_name"] = "Bash", ["tool_input"] = new Dictionary<string, object> { ["command"] = "echo raw-secret" }, ["kind"] = "tool", ["preview"] = "echo ***", ["cwd"] = @"C:\work", ["expires_ms"] = 1795000000000L },
                new Dictionary<string, object>
                {
                    ["id"] = 4, ["session_id"] = "s1", ["tool_name"] = "AskUserQuestion", ["kind"] = "question", ["preview"] = "Proceed?", ["expires_ms"] = 1795000000000L,
                    ["tool_input"] = new Dictionary<string, object>
                    {
                        ["questions"] = new object[]
                        {
                            new Dictionary<string, object> { ["question"] = "Proceed?", ["header"] = "Go", ["multiSelect"] = false, ["options"] = new object[] { new Dictionary<string, object> { ["label"] = "Yes", ["description"] = "Carry on" }, new Dictionary<string, object> { ["label"] = "No", ["description"] = "Stop here" } } }
                        }
                    }
                }
            },
            ["resolved"] = new object[0]
        };

        static Dictionary<string, object> LatticeSession(string id, string mark) => new Dictionary<string, object> { ["id"] = id, [mark] = true };

        static IEnumerable<Dictionary<string, object>> Inside(object value) =>
            value is Dictionary<string, object> fields ? new[] { fields }.Concat(fields.Values.SelectMany(Inside)) : value is object[] items ? items.SelectMany(Inside) : Enumerable.Empty<Dictionary<string, object>>();

        static Dictionary<string, object> Pressable(object view, string act, long request) =>
            Inside(view).First(one => one.Str("act") == act && one.Long("request") == request);

        static bool Same(object got, string expected) => Json.Sorted(got) == Json.Sorted(Json.Read(expected));

        long AskAgents(Dictionary<string, object> with, params object[] fields)
        {
            fakeSession.Write(Json.Message("modAsk", new object[] { "request", ++modAsks, "mod", "agents", "what", "press", "with", with }.Concat(fields).ToArray()));
            return modAsks;
        }

        async Task FakeModsAgents()
        {
            Expect(agentsMod != null, NeedsMods);
            if (fake == null) await FakePair();
            var feature = Of<ModsFeature>();
            var beaconHome = Environment.GetEnvironmentVariable("BEACON_HOME");
            var latticeData = Environment.GetEnvironmentVariable("LATTICE_DATA");
            var idle = PcInput.Idle;
            var locked = link.DesktopLocked;
            Dictionary<string, object> Page(long id) => Json.Named("id", id, "mod", "agents", "widget", "sessions");
            await LookForMods();
            if (feature.Mods.All(mod => mod.Id != "agents"))
            {
                var answer = await feature.Get(feature.Offers.Single(offer => offer.Id == "agents"), false);
                Expect(answer.Error == null, "the Agents mod to be added, got " + answer.Error);
            }
            await NewSession();
            PhoneShows(false, false, Page(1));
            await PcSendsNo("modView", 700);
            LatticeServer lattice = null;
            using (var server = new BeaconServer(beaconHome))
            {
                try
                {
                    server.Publish(BeaconState(true));
                    Expect(server.Subscribers == 0, "nothing to listen to Beacon while the mod is off");
                    await SwitchMod("agents", true);
                    await ModIs("agents", "ready", 20);
                    PhoneShows(false, false, Page(2));
                    var page = await Viewed(2, view => Inside(view).Any(one => one.Str("act") == "answer"));
                    var whole = Json.Write(page);
                    Expect(whole.Contains("Fix the build") && whole.Contains("echo ***") && whole.Contains("Proceed?") && !whole.Contains("raw-secret"), "the requests with their masked preview and without the raw input, got " + whole);
                    var decisions = Inside(page).Where(one => one.TryGetValue("press", out var press) && Inside(press).Any(with => with.Str("act") == "allow")).ToList();
                    Expect(decisions.Count > 0 && decisions.All(button => button.Bool("guarded")), "a decision only on an unlocked phone, got " + Json.Write(decisions));
                    await Until("one subscribed connection", () => server.Subscribers == 1, 5);

                    var decided = await Answered(AskAgents(Pressable(page, "allow", 3)));
                    Expect(!decided.ContainsKey("error") && Same(server.Requests.Last(), "{\"op\":\"decide\",\"id\":3,\"decision\":{\"type\":\"allow\"}}"), "allow from the phone to reach Beacon, got " + Json.Write(decided) + " " + Json.Write(server.Requests.LastOrDefault()));
                    Expect((await Answered(AskAgents(Pressable(page, "allow", 3)))).ContainsKey("error"), "the same request not to be answered twice");
                    Expect((await Answered(AskAgents(Pressable(page, "answer", 4)))).ContainsKey("error"), "a question without an answer refused");
                    var answered = await Answered(AskAgents(Pressable(page, "answer", 4), "chosen", Json.Named("4/0", new[] { "Yes" })));
                    Expect(!answered.ContainsKey("error") && Same(server.Requests.Last(), "{\"op\":\"decide\",\"id\":4,\"decision\":{\"type\":\"answer\",\"answers\":{\"Proceed?\":\"Yes\"}}}"), "the answer to reach Beacon, got " + Json.Write(answered));
                    var count = server.Requests.Count;
                    foreach (var refused in new[] { Json.Named("act", "allow", "request", 99, "session", "s1"), Json.Named("act", "allowAlways", "request", 3, "session", "s1"), Json.Named("act", "say", "session", "s2") })
                        Expect((await Answered(AskAgents(refused, "text", "hello"))).ContainsKey("error"), Json.Write(refused) + " to be refused");
                    Expect((await Answered(AskAgents(Json.Named("act", "say", "session", "s1"), "text", new string('x', 8001)))).ContainsKey("error") && server.Requests.Count == count, "a message over 8,000 characters refused, and nothing refused to reach Beacon");
                    var said = await Answered(AskAgents(Json.Named("act", "say", "session", "s1"), "text", "e2e prompt words", "once", "agents-kept-text-01"));
                    Expect(!said.ContainsKey("error") && Same(server.Requests.Last(), "{\"op\":\"queue_prompt\",\"session_id\":\"s1\",\"text\":\"e2e prompt words\"}"), "a message from the phone to be queued, got " + Json.Write(said));
                    await Answered(AskAgents(Json.Named("act", "say", "session", "s1"), "text", "e2e prompt words", "once", "agents-kept-text-01"));
                    Expect(server.Requests.Count == count + 1, "a message with the same name to be queued once");

                    link.SetDesktopState(false, false);
                    PcInput.Idle = () => TimeSpan.Zero;
                    server.Publish(BeaconState(false));
                    PhoneShows(false, true);
                    await Waiting("nothing waiting", waiting => waiting.Length == 0);
                    var next = BeaconState(true);
                    foreach (var pending in ((object[])next["pending"]).Cast<Dictionary<string, object>>()) pending["id"] = pending.Long("id") + 10;
                    foreach (var pending in ((object[])next["pending"]).Cast<Dictionary<string, object>>()) pending["expires_ms"] = DateTimeOffset.UtcNow.AddMinutes(10).ToUnixTimeMilliseconds();
                    server.Publish(next);
                    await PcSendsNo("modNotices", 2500);
                    PcInput.Idle = () => TimeSpan.FromMinutes(3);
                    var asked = await Waiting("the requests once nobody is at the PC", waiting => waiting.Length == 2);
                    Expect(asked.All(notice => notice.Str("mod") == "agents" && notice.Str("about") == "session/s1" && notice.List("buttons").Any()), "notices that can be answered, got " + Json.Write(asked));
                    PcInput.Idle = () => TimeSpan.Zero;
                    await Waiting("the requests taken back while the PC is in use", waiting => waiting.Length == 0);
                    link.SetDesktopState(true, false);
                    await Waiting("the requests while the PC is locked", waiting => waiting.Length == 2);
                    link.SetDesktopState(false, false);

                    PhoneShows(false, false, Page(3));
                    lattice = new LatticeServer(latticeData);
                    lattice.Publish(new Dictionary<string, object> { ["takes"] = new object[] { "text", "say", "interrupt" }, ["sessions"] = new object[] { LatticeSession("c1", "terminal") }, ["folders"] = new object[0], ["agents"] = new object[] { "codex" } });
                    var state = BeaconState(false);
                    state["sessions"] = ((object[])state["sessions"]).Concat(new object[] { new Dictionary<string, object> { ["session_id"] = "codex:c1", ["provider"] = "codex", ["state"] = "working", ["display_title"] = "Review queue", ["last_event_ms"] = 1 } }).ToArray();
                    server.Publish(state);
                    await Viewed(3, view => Json.Write(view).Contains("Review queue"));
                    await Until("Lattice to be followed", () => lattice.Subscribers == 1, 10);
                    await Task.Delay(500);
                    Expect(!(await Answered(AskAgents(Json.Named("act", "say", "session", "codex:c1"), "text", "Tests too"))).ContainsKey("error") && Same(lattice.Requests.Last(), "{\"op\":\"say\",\"id\":\"c1\",\"text\":\"Tests too\"}"), "a message into an agent in Lattice, got " + Json.Write(lattice.Requests.LastOrDefault()));
                    Expect(!(await Answered(AskAgents(Json.Named("act", "stop", "session", "codex:c1")))).ContainsKey("error") && Same(lattice.Requests.Last(), "{\"op\":\"interrupt\",\"id\":\"c1\"}"), "the stop to reach Lattice");
                    Expect((await Answered(AskAgents(Json.Named("act", "say", "session", "codex:c1"), "text", "refuse this"))).Str("error") == "That session is not open any more", "Lattice's own words to reach the phone");

                    await SwitchMod("agents", false);
                    await Until("the subscriptions to close with the mod", () => server.Subscribers == 0 && lattice.Subscribers == 0, 10);
                    var log = File.ReadAllText(Path.Combine(Log.LogsDir, "duet.log"));
                    Expect(!log.Contains(server.Token) && !log.Contains("e2e prompt words") && !log.Contains("raw-secret") && !log.Contains("Fix the build"), "nothing of the agents in Duet's log");
                }
                finally
                {
                    PcInput.Idle = idle;
                    link.SetDesktopState(locked, false);
                    lattice?.Dispose();
                }
            }
            File.Delete(Path.Combine(beaconHome, "endpoint"));
            if (lattice != null) File.Delete(Path.Combine(latticeData, "endpoint"));
            Directory.CreateDirectory(Path.Combine(beaconHome, "bin", "codex"));
            File.WriteAllText(Path.Combine(beaconHome, "bin", "codex", "beacon-hook.exe"), "");
            await SwitchMod("agents", true);
            await Until("the mod to say that Beacon is closed", () => feature.Mods.Single(mod => mod.Id == "agents").Words?.Contains("isn't running on your PC") == true, 20);
            await SwitchMod("agents", false);
        }
    }
}
