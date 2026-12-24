using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace Duet.E2E
{
    sealed partial class Harness
    {
        static string ClaudeLine(string type, object content, bool meta = false, DateTime? at = null) => Json.Write(new Dictionary<string, object>
        {
            ["type"] = type, ["isSidechain"] = false, ["isMeta"] = meta, ["timestamp"] = (at ?? new DateTime(2026, 12, 23, 1, 0, 0)).ToString("yyyy-MM-ddTHH:mm:ss.fffZ"),
            ["message"] = new Dictionary<string, object> { ["role"] = type, ["content"] = content }
        }) + "\n";

        static object[] ClaudePart(string type, params object[] fields)
        {
            var part = Json.Message(type, fields);
            part.Remove("t");
            part["type"] = type;
            return new object[] { part };
        }

        static Dictionary<string, object> AgentsState(string folder, string transcript, string state, bool attended) => new Dictionary<string, object>
        {
            ["sessions"] = new object[]
            {
                new Dictionary<string, object> { ["session_id"] = "s1", ["provider"] = "claude", ["state"] = state, ["display_title"] = "Fix the build", ["project"] = "duet", ["can_wake"] = attended, ["cwd"] = folder, ["transcript_path"] = transcript, ["attended"] = attended, ["last_error"] = "Out of tokens", ["last_event_ms"] = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() }
            },
            ["pending"] = new object[0]
        };

        async Task PhoneAgents()
        {
            var beacon = Of<BeaconFeature>();
            var work = Path.GetFullPath(Path.Combine(Log.DataDir, "phone-agents"));
            Directory.CreateDirectory(work);
            var transcript = Path.Combine(work, "s1.jsonl");
            var asked = DateTime.UtcNow.AddMinutes(-9);
            File.WriteAllText(transcript, string.Concat(Enumerable.Range(1, 45).Select(number => ClaudeLine("user", "Earlier question " + number, at: asked.AddDays(-1)) + ClaudeLine("assistant", ClaudePart("text", "text", "Earlier answer " + number), at: asked.AddDays(-1))))
                + ClaudeLine("user", "The release build fails. Find out why and fix it.", at: asked)
                + ClaudeLine("assistant", ClaudePart("text", "text", "I'll look at the build log first."), at: asked.AddSeconds(20))
                + string.Concat(new[] { "Read the build log", "Find where the icon is used", "Run the build again" }.Select((step, index) => ClaudeLine("assistant", ClaudePart("tool_use", "name", "Bash", "input", new Dictionary<string, object> { ["description"] = step }), at: asked.AddSeconds(40 + index * 20))))
                + ClaudeLine("assistant", ClaudePart("text", "text", "The build works again.\n\n**Cause:** `Icon.Send` was renamed, but two pages still used the old name.\n\n- Updated both pages\n- Added a check that every icon exists"), at: asked.AddMinutes(4)));
            var started = new List<ProcessStartInfo>();
            var launch = AgentLauncher.Launch;
            var idle = PcInput.Idle;
            AgentLauncher.Launch = start =>
            {
                started.Add(start);
                return true;
            };
            using (var server = new BeaconServer(Environment.GetEnvironmentVariable("BEACON_HOME")))
            {
                try
                {
                    server.Publish(AgentsState(work, transcript, "idle", true));
                    beacon.SetEnabled(true);
                    await OpenPhoneAgents("Notify me about agents");
                    await phone.TapAsync("Fix the build");
                    await phone.WaitForAsync("the agent's answer", node => node.Text == "The build works again.", 15);
                    var answer = await phone.ScreenAsync();
                    Expect(answer.Any(node => node.Text == "Updated both pages") && answer.Any(node => node.Text.StartsWith("Cause: Icon.Send was renamed")) && !answer.Any(node => node.Text.Contains("**")), "the answer's paragraphs and list with their formatting, got " + string.Join(" | ", answer.Select(node => node.Text)));
                    Expect(answer.Any(node => node.Text == "3 steps"), "the steps between two messages folded into one row");
                    await SnapshotPhone("agents-conversation");
                    await phone.TapAsync("3 steps");
                    await phone.WaitForAsync("the open steps", node => node.Text == "Bash: Find where the icon is used", 10);

                    await phone.TapAsync("Reply to Fix the build");
                    await phone.ShellAsync("input text Ship%sit");
                    await phone.TapAsync("Send reply to Fix the build");
                    await Until("the reply queued in Beacon", () => server.Requests.Any(request => request.Str("op") == "queue_prompt" && request.Str("text") == "Ship it" && request.Str("session_id") == "s1"), 10);
                    await phone.WaitForAsync("the reply in the conversation", node => node.Text == "Sent", 10);
                    File.AppendAllText(transcript, ClaudeLine("user", "Ship it", at: DateTime.UtcNow));
                    server.Publish(AgentsState(work, transcript, "working", true));
                    await phone.WaitUntilGoneAsync("the sent mark once the conversation has the message", node => node.Text == "Sent", 10);
                    await SnapshotPhone("agents-working");
                    await phone.ShellAsync("input keyevent KEYCODE_BACK");
                    for (var swipe = 0; swipe < 14 && !(await phone.ScreenAsync()).Any(node => node.Text == "Earlier question 1"); swipe++) await phone.ShellAsync("input swipe 540 700 540 1900 120");
                    await phone.WaitForAsync("the start of the conversation after scrolling up", node => node.Text == "Earlier question 1", 10);
                    await phone.TapAsync("Go to the latest");
                    await phone.WaitForAsync("the latest message again", node => node.Text == "Ship it", 10);

                    await phone.ShellAsync("input keyevent KEYCODE_HOME");
                    for (var tries = 0; !Regex.IsMatch(await phone.ShellAsync("dumpsys activity activities"), "Hist[^\n]*" + Phone.Package + "(?:(?!Hist)[\\s\\S])*?state=STOPPED"); tries++)
                    {
                        Expect(tries < 20, "Duet to leave the screen");
                        await Task.Delay(500);
                    }
                    PcInput.Idle = () => TimeSpan.Zero;
                    server.Publish(AgentsState(work, transcript, "done", true));
                    await Task.Delay(5000);
                    Expect(!(await phone.ShellAsync("dumpsys notification --noredact")).Contains("Fix the build finished"), "no notification while the PC is in use");
                    PcInput.Idle = () => TimeSpan.FromHours(1);
                    for (var tries = 0; !(await phone.ShellAsync("dumpsys notification --noredact")).Contains("Fix the build finished"); tries++)
                    {
                        Expect(tries < 20, "a notification that the agent finished");
                        await Task.Delay(500);
                    }
                    await phone.LaunchAsync();

                    link.Disconnect();
                    await phone.TapAsync("Reply to Fix the build");
                    await phone.ShellAsync("input text Tag%sit");
                    await phone.TapAsync("Send reply to Fix the build");
                    await phone.WaitForAsync("the message kept while the PC is away", node => node.Text == "Waiting for your PC", 10);
                    await SnapshotPhone("agents-offline");
                    link.Reconnect();
                    await Until("the kept message after reconnecting", () => server.Requests.Any(request => request.Str("op") == "queue_prompt" && request.Str("text") == "Tag it"), 40);

                    if (AgentLauncher.Agents.Length > 0)
                    {
                        await OpenPhoneAgents();
                        await phone.TapAsync("New agent");
                        await phone.TapAsync("What should it do?");
                        await phone.ShellAsync("input text Write%sthe%snotes");
                        await SnapshotPhone("agents-new");
                        var agent = AgentLauncher.Agents[0] == "claude" ? "Claude Code" : "Codex";
                        await phone.TapAsync("Start " + agent + " in phone-agents");
                        await Until("the new agent started on the PC", () => started.Count == 1, 10);
                        Expect(started[0].Arguments == "-- \"Write the notes\"" && started[0].WorkingDirectory == work, "the first message in the chosen folder, got " + started[0].Arguments);
                        await phone.WaitForAsync("the list of agents again", node => node.Text == "Fix the build", 10);
                    }
                }
                finally
                {
                    AgentLauncher.Launch = launch;
                    PcInput.Idle = idle;
                    beacon.SetEnabled(false);
                    link.Settings.BeaconFolders.Clear();
                }
            }
        }

        async Task PhoneLattice()
        {
            var beacon = Of<BeaconFeature>();
            var work = Path.GetFullPath(Path.Combine(Log.DataDir, "phone-lattice"));
            Directory.CreateDirectory(work);
            var agentPipe = Environment.GetEnvironmentVariable("LATTICE_DATA");
            Dictionary<string, object> state(string codex) => new Dictionary<string, object>
            {
                ["pending"] = new object[0],
                ["sessions"] = new[] { Tuple.Create("codex:c1", "codex", codex, "Add the search"), Tuple.Create("antigravity:a1", "antigravity", "working", "Draw the map") }.Select(session => (object)new Dictionary<string, object>
                {
                    ["session_id"] = session.Item1, ["provider"] = session.Item2, ["state"] = session.Item3, ["display_title"] = session.Item4, ["cwd"] = work, ["last_event_ms"] = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()
                }).ToArray()
            };
            using (var server = new BeaconServer(Environment.GetEnvironmentVariable("BEACON_HOME")))
            using (var lattice = new LatticeServer(agentPipe))
            {
                try
                {
                    server.Publish(state("working"));
                    lattice.Publish(new Dictionary<string, object>
                    {
                        ["takes"] = new object[] { "text", "say", "interrupt" }, ["sessions"] = new object[] { LatticeSession("c1", "terminal") }, ["folders"] = new object[] { work }, ["agents"] = new object[] { "codex", "antigravity" },
                        ["limits"] = new object[] { new Dictionary<string, object> { ["name"] = "Claude Code", ["windows"] = new object[] { new Dictionary<string, object> { ["name"] = "5 hours", ["used"] = 62, ["resets"] = DateTimeOffset.UtcNow.AddMinutes(90).ToUnixTimeMilliseconds() }, new Dictionary<string, object> { ["name"] = "Week", ["used"] = 91, ["resets"] = null } } } }
                    });
                    beacon.SetEnabled(true);
                    await OpenPhoneAgents();
                    await phone.WaitForAsync("the plan limits", node => node.Text == "62%", 15);
                    await SnapshotPhone("lattice-agents");
                    await phone.TapAsync("Draw the map");
                    await phone.WaitForAsync("why this agent takes no message", node => node.Text.StartsWith("To message this agent while it works"), 10);
                    await phone.ShellAsync("input keyevent KEYCODE_BACK");
                    await phone.TapAsync("Add the search");

                    await phone.TapAsync("Reply to Add the search");
                    await phone.ShellAsync("input text Tests%stoo");
                    await phone.TapAsync("Send reply to Add the search");
                    await Until("the message typed into the agent in Lattice", () => lattice.Requests.Any(request => request.Str("op") == "say" && request.Str("id") == "c1" && request.Str("text") == "Tests too"), 10);
                    await phone.ShellAsync("input keyevent KEYCODE_BACK");
                    await phone.TapAsync("About this session");
                    await phone.TapAsync("Show in Lattice on your PC");
                    await Until("the session shown in Lattice", () => lattice.Requests.Any(request => request.Str("op") == "open" && request.Str("id") == "c1" && !request.Bool("resume")), 10);
                    await SnapshotPhone("lattice-conversation");
                    await phone.TapAsync("Stop Add the search");
                    await Until("the stop to reach Lattice", () => lattice.Requests.Any(request => request.Str("op") == "interrupt" && request.Str("id") == "c1"), 10);
                    server.Publish(state("done"));
                    await phone.WaitUntilGoneAsync("Stop after the agent stopped", node => node.Text == "Stop Add the search", 10);
                }
                finally
                {
                    beacon.SetEnabled(false);
                    link.Settings.BeaconFolders.Clear();
                    File.Delete(Path.Combine(agentPipe, "endpoint"));
                }
            }
        }

        async Task OpenPhoneAgents(params string[] switches)
        {
            await PhoneHome();
            if (switches.Length > 0)
            {
                await phone.TapAsync("Settings");
                foreach (var name in switches) await phone.SetToggleAsync(name, true);
            }
            var tab = await phone.WaitForAsync("the Agents tab", node => node.Text == "Agents" && node.Y > 2100, 15);
            await phone.ShellAsync("input tap " + tab.X + " " + tab.Y);
        }

        async Task FakeAgents()
        {
            if (fake == null) await FakePair();
            var beacon = Of<BeaconFeature>();
            var work = Path.GetFullPath(Path.Combine(Log.DataDir, "agents"));
            var home = Path.Combine(work, "projects", "duet");
            Directory.CreateDirectory(home);
            var transcript = Path.Combine(home, "s1.jsonl");
            File.WriteAllText(transcript, ClaudeLine("user", "<system-reminder>hidden</system-reminder>Fix the build")
                + ClaudeLine("user", "a skill's own text", true)
                + ClaudeLine("assistant", ClaudePart("thinking", "thinking", "private"))
                + ClaudeLine("assistant", ClaudePart("tool_use", "name", "Bash", "input", new Dictionary<string, object> { ["command"] = "echo raw-secret", ["description"] = "Run the tests" }))
                + ClaudeLine("user", ClaudePart("tool_result", "content", "raw output"))
                + ClaudeLine("assistant", ClaudePart("text", "text", "All **green** now")));
            var started = new List<ProcessStartInfo>();
            var launch = AgentLauncher.Launch;
            AgentLauncher.Launch = start =>
            {
                started.Add(start);
                return true;
            };
            using (var server = new BeaconServer(Environment.GetEnvironmentVariable("BEACON_HOME")))
            {
                try
                {
                    server.Publish(AgentsState(work, transcript, "idle", false));
                    beacon.SetEnabled(true);
                    fakeSession.Write(Json.Message("beaconWatch", "on", true));
                    var relayed = await PcSent("the agents snapshot", message => message.Str("t") == "beacon" && message.ContainsKey("sessions"));
                    var session = List(relayed, "sessions").Single();
                    Expect(session.Bool("background") && session.Str("error") == "Out of tokens" && ((object[])relayed["folders"]).SequenceEqual(new object[] { work }), "the background mark, the last error and the folder for new sessions, got " + Json.Write(relayed));

                    fakeSession.Write(Json.Message("beaconTalk", "request", 21, "sessionId", "s1"));
                    var talk = await BeaconResult(21);
                    Expect(talk.Bool("ok"), "the conversation of the session, got " + Json.Write(talk));
                    var entries = List(talk, "entries");
                    Expect(talk.Bool("fresh") && entries.Select(entry => entry.Str("role") + "=" + entry.Str("text")).SequenceEqual(new[] { "user=Fix the build", "tool=Bash: Run the tests", "agent=All **green** now" }), "the conversation without reminders, thinking and raw tool input, got " + Json.Write(talk));
                    Expect(talk.Long("start") == 0 && talk.Long("end") == new FileInfo(transcript).Length, "cursors at both ends of the file");

                    File.AppendAllText(transcript, ClaudeLine("user", "Now ship it") + "{\"type\":\"assistant\",\"half");
                    fakeSession.Write(Json.Message("beaconTalk", "request", 22, "sessionId", "s1", "after", talk.Long("end")));
                    var next = await BeaconResult(22);
                    Expect(!next.Bool("fresh") && List(next, "entries").Single().Str("text") == "Now ship it" && next.Long("end") < new FileInfo(transcript).Length, "only the new message, stopping before the unfinished line, got " + Json.Write(next));

                    const string Relayed = "The user sent this follow-up from Beacon: ";
                    File.WriteAllText(transcript, ClaudeLine("user", "<task-notification>\n<summary>Stop hook feedback</summary>\n</task-notification>\n<system-reminder>\nStop hook blocking error from command \"Stop\": " + Relayed + "yes, go\n</system-reminder>")
                        + ClaudeLine("user", "Stop hook feedback:\n" + Relayed + "and\nthen stop", true)
                        + ClaudeLine("user", "Stop hook feedback:\nThe lint failed", true)
                        + ClaudeLine("assistant", ClaudePart("text", "text", "It says: " + Relayed + "yes")));
                    fakeSession.Write(Json.Message("beaconTalk", "request", 30, "sessionId", "s1"));
                    var followed = List(await BeaconResult(30), "entries");
                    Expect(followed.Select(entry => entry.Str("role") + "=" + entry.Str("text")).SequenceEqual(new[] { "user=yes, go", "user=and\nthen stop", "agent=It says: " + Relayed + "yes" }), "the messages sent through Beacon as the user's own words, got " + Json.Write(followed));

                    File.WriteAllText(transcript, string.Concat(Enumerable.Range(0, 100).Select(number => ClaudeLine("user", "Message " + number))));
                    fakeSession.Write(Json.Message("beaconTalk", "request", 23, "sessionId", "s1"));
                    var latest = List(await BeaconResult(23), "entries");
                    Expect(latest.Count == 30 && latest[0].Str("text") == "Message 70" && latest[29].Str("text") == "Message 99", "the latest thirty messages, got " + latest.Count + " from " + latest[0].Str("text"));
                    fakeSession.Write(Json.Message("beaconTalk", "request", 24, "sessionId", "s1", "before", latest[0].Long("id")));
                    var earlier = List(await BeaconResult(24), "entries");
                    Expect(earlier.Count == 30 && earlier[29].Str("text") == "Message 69", "the thirty before them, got " + earlier.Last().Str("text"));

                    if (AgentLauncher.Agents.Contains("claude"))
                    {
                        Expect(session.Bool("canContinue"), "an idle session Beacon can't wake offered for continuing");
                        fakeSession.Write(Json.Message("beaconContinue", "request", 25, "sessionId", "s1", "text", "--say \"hi\" \\"));
                        Expect((await BeaconResult(25)).Bool("ok"), "the session continued");
                        Expect(started.Last().Arguments == "--resume \"s1\" -- \"--say \\\"hi\\\" \\\\\"" && started.Last().WorkingDirectory == work && started.Last().EnvironmentVariables["CLAUDE_CONFIG_DIR"] == work && !started.Last().UseShellExecute, "claude resumed in its folder and account with the text as one argument, got " + started.Last().Arguments);
                        fakeSession.Write(Json.Message("beaconStart", "request", 26, "agent", "claude", "folder", work, "text", "Start here"));
                        Expect((await BeaconResult(26)).Bool("ok") && started.Last().Arguments == "-- \"Start here\"", "a new session started with its first message");
                        server.Publish(AgentsState(work, transcript, "working", false));
                        await PcSent("the working session", message => message.Str("t") == "beacon" && List(message, "sessions").Single().Str("state") == "working");
                        fakeSession.Write(Json.Message("beaconContinue", "request", 27, "sessionId", "s1", "text", "again"));
                        Expect((await BeaconResult(27)).Str("error") == "prompt-unavailable", "a working session not opened twice");
                    }
                    var count = started.Count;
                    fakeSession.Write(Json.Message("beaconStart", "request", 28, "agent", "claude", "folder", @"C:\Windows", "text", "Start here"));
                    Expect((await BeaconResult(28)).Str("error") == "invalid", "a folder no session has used refused");
                    fakeSession.Write(Json.Message("beaconStart", "request", 29, "agent", "cmd", "folder", work, "text", "Start here"));
                    Expect((await BeaconResult(29)).Str("error") == "invalid" && started.Count == count, "a program that is not an agent refused");
                }
                finally
                {
                    AgentLauncher.Launch = launch;
                    fakeSession.Write(Json.Message("beaconWatch", "on", false));
                    beacon.SetEnabled(false);
                    link.Settings.BeaconFolders.Clear();
                }
            }
        }

        static Dictionary<string, object> LatticeSession(string id, string mark) => new Dictionary<string, object> { ["id"] = id, [mark] = true };

        async Task<Dictionary<string, object>> AgentsWhere(string what, Func<Dictionary<string, object>, bool> match) =>
            await PcSent(what, message => message.Str("t") == "beacon" && message.ContainsKey("sessions") && match(message));

        async Task FakeLattice()
        {
            if (fake == null) await FakePair();
            var beacon = Of<BeaconFeature>();
            var work = Path.GetFullPath(Path.Combine(Log.DataDir, "lattice-work"));
            var project = Path.Combine(work, "project");
            var inside = Path.Combine(project, "src", "deep");
            var other = Path.Combine(work, "other");
            foreach (var folder in new[] { inside, other, Path.Combine(project, ".git") }) Directory.CreateDirectory(folder);
            Dictionary<string, object> session(string id, string provider, string state) => new Dictionary<string, object> { ["session_id"] = id, ["provider"] = provider, ["state"] = state, ["display_title"] = id, ["cwd"] = inside, ["last_event_ms"] = 1 };
            var state = new Dictionary<string, object> { ["pending"] = new object[0], ["sessions"] = new object[] { session("codex:c1", "codex", "working"), session("antigravity:a1", "antigravity", "done"), session("s1", "claude", "idle") } };
            var snapshot = new Dictionary<string, object>
            {
                ["sessions"] = new object[] { LatticeSession("c1", "terminal"), LatticeSession("a1", "resumable") }, ["folders"] = new object[] { inside, other }, ["agents"] = new object[] { "claude", "codex", "antigravity" },
                ["limits"] = new object[] { new Dictionary<string, object> { ["name"] = "Claude Code, Sam", ["windows"] = new object[] { new Dictionary<string, object> { ["name"] = "5 hours", ["used"] = 62.6, ["resets"] = 1800000000000 }, new Dictionary<string, object> { ["name"] = "Week", ["used"] = 4, ["resets"] = null } } } }
            };
            var started = new List<ProcessStartInfo>();
            var launch = AgentLauncher.Launch;
            AgentLauncher.Launch = start =>
            {
                started.Add(start);
                return true;
            };
            var agentPipe = Environment.GetEnvironmentVariable("LATTICE_DATA");
            LatticeServer lattice = null;
            using (var server = new BeaconServer(Environment.GetEnvironmentVariable("BEACON_HOME")))
            {
                try
                {
                    server.Publish(state);
                    beacon.SetEnabled(true);
                    fakeSession.Write(Json.Message("beaconWatch", "on", true));
                    var alone = await AgentsWhere("the sessions without Lattice", message => true);
                    Expect(((object[])alone["folders"]).SequenceEqual(new object[] { project }), "the project of a session instead of the folder deep inside it, got " + Json.Write(alone["folders"]));
                    Expect(List(alone, "sessions").All(item => !item.Bool("canMessage") && !item.Bool("canStop") && !item.Bool("canShow")) && !alone.Bool("lattice"), "no messages or stops for agents nobody can reach, got " + Json.Write(alone));

                    lattice = new LatticeServer(agentPipe);
                    lattice.Publish(snapshot);
                    var older = await AgentsWhere("the limits of a Lattice that takes no messages yet", message => List(message, "limits").Count == 1);
                    Expect(!older.Bool("lattice") && List(older, "sessions").All(item => !item.Bool("canMessage")) && !((object[])older["agents"]).Contains("antigravity"), "nothing sent to a Lattice that would lose it, got " + Json.Write(older));
                    var windows = List(List(older, "limits").Single(), "windows");
                    Expect(windows[0].Int("used") == 63 && windows[0].Long("resets") == 1800000000000 && !windows[1].ContainsKey("resets"), "the plan limits, got " + Json.Write(windows));

                    snapshot["takes"] = new object[] { "text", "say", "interrupt" };
                    lattice.Publish(snapshot);
                    var together = await AgentsWhere("the sessions with Lattice", message => message.Bool("lattice"));
                    var sessions = List(together, "sessions").ToDictionary(item => item.Str("id"));
                    Expect(sessions["codex:c1"].Bool("canMessage") && !sessions["codex:c1"].Bool("canPrompt") && sessions["codex:c1"].Bool("canStop") && sessions["codex:c1"].Bool("canShow"), "a working Codex in Lattice to take messages and stop, got " + Json.Write(sessions["codex:c1"]));
                    Expect(!sessions["antigravity:a1"].Bool("canMessage") && sessions["antigravity:a1"].Bool("canContinue") && !sessions["antigravity:a1"].Bool("canStop"), "a finished Antigravity to be continued, got " + Json.Write(sessions["antigravity:a1"]));
                    Expect(((object[])together["agents"]).Contains("antigravity") && ((object[])together["folders"]).SequenceEqual(new object[] { project, other }), "Lattice's agents and projects for a new session, got " + Json.Write(together["folders"]));

                    var asks = new[]
                    {
                        Tuple.Create(Json.Message("beaconPrompt", "sessionId", "codex:c1", "text", "Tests too"), "{\"op\":\"say\",\"id\":\"c1\",\"text\":\"Tests too\"}"),
                        Tuple.Create(Json.Message("beaconInterrupt", "sessionId", "codex:c1"), "{\"op\":\"interrupt\",\"id\":\"c1\"}"),
                        Tuple.Create(Json.Message("beaconShow", "sessionId", "antigravity:a1"), "{\"op\":\"open\",\"id\":\"a1\",\"resume\":false}"),
                        Tuple.Create(Json.Message("beaconContinue", "sessionId", "antigravity:a1", "text", "Go on"), "{\"op\":\"open\",\"id\":\"a1\",\"resume\":true,\"text\":\"Go on\",\"quiet\":true}"),
                        Tuple.Create(Json.Message("beaconStart", "agent", "antigravity", "folder", other, "text", "Begin"), "{\"op\":\"start\",\"agent\":\"antigravity\",\"folder\":" + Json.Write(other) + ",\"text\":\"Begin\",\"quiet\":true}")
                    };
                    for (var index = 0; index < asks.Length; index++)
                    {
                        asks[index].Item1["request"] = 40 + index;
                        fakeSession.Write(asks[index].Item1);
                        Expect((await BeaconResult(40 + index)).Bool("ok") && Json.Write(lattice.Requests.Last()) == asks[index].Item2, "Lattice to get " + asks[index].Item2 + ", got " + Json.Write(lattice.Requests.LastOrDefault()));
                    }
                    fakeSession.Write(Json.Message("beaconPrompt", "request", 46, "sessionId", "codex:c1", "text", "refuse this"));
                    Expect((await BeaconResult(46)).Str("error") == "That session is not open any more", "Lattice's own words to reach the phone");
                    fakeSession.Write(Json.Message("beaconInterrupt", "request", 47, "sessionId", "antigravity:a1"));
                    Expect((await BeaconResult(47)).Str("error") == "not-working", "a finished agent not stopped again");
                    fakeSession.Write(Json.Message("beaconShow", "request", 48, "sessionId", "s1"));
                    Expect((await BeaconResult(48)).Str("error") == "unknown" && started.Count == 0 && server.Requests.IsEmpty, "a session Lattice does not know not shown there");

                    lattice.Dispose();
                    await AgentsWhere("the sessions after Lattice closed", message => !message.Bool("lattice") && List(message, "sessions").All(item => !item.Bool("canMessage")));

                    lattice = new LatticeServer(agentPipe);
                    File.AppendAllText(Path.Combine(agentPipe, "endpoint"), "2");
                    await Until("a Lattice that is newer than Duet understands", () => beacon.LatticeNeedsNewerDuet, 10);
                    Expect(lattice.Subscribers == 0 && !beacon.WithLattice, "Duet to leave a newer Lattice alone");
                }
                finally
                {
                    AgentLauncher.Launch = launch;
                    fakeSession.Write(Json.Message("beaconWatch", "on", false));
                    beacon.SetEnabled(false);
                    link.Settings.BeaconFolders.Clear();
                    lattice?.Dispose();
                    if (lattice != null) File.Delete(Path.Combine(agentPipe, "endpoint"));
                }
            }
        }
    }
}
