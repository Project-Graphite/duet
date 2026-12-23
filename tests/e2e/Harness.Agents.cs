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
                    await OpenPhoneAgents("Notify me when an agent finishes or stops");
                    await phone.TapAsync("Fix the build");
                    await phone.WaitForAsync("the agent's answer with its formatting", node => node.Text.StartsWith("The build works again.") && node.Text.Contains("• Updated both pages") && !node.Text.Contains("**"), 15);
                    Expect((await phone.ScreenAsync()).Any(node => node.Text == "3 steps"), "the steps between two messages folded into one row");
                    await SnapshotAgents("agents-conversation");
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
                    await SnapshotAgents("agents-working");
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
                    server.Publish(AgentsState(work, transcript, "done", true));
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
                    await SnapshotAgents("agents-offline");
                    link.Reconnect();
                    await Until("the kept message after reconnecting", () => server.Requests.Any(request => request.Str("op") == "queue_prompt" && request.Str("text") == "Tag it"), 40);

                    if (AgentLauncher.Agents.Length > 0)
                    {
                        await OpenPhoneAgents();
                        await phone.TapAsync("New agent");
                        await phone.TapAsync("What should it do?");
                        await phone.ShellAsync("input text Write%sthe%snotes");
                        await SnapshotAgents("agents-new");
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
                    beacon.SetEnabled(false);
                    link.Settings.BeaconFolders.Clear();
                }
            }
        }

        async Task OpenPhoneAgents(params string[] switches)
        {
            await PhoneHome();
            await phone.TapAsync("Settings");
            await phone.TapScrolledAsync("Extensions");
            foreach (var name in switches.Concat(new[] { "Show the Agents page" })) await phone.SetToggleAsync(name, true);
            await PhoneHome();
            await phone.TapAsync("Agents");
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
    }
}
