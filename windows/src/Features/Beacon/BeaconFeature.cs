using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace Duet
{
    partial class Settings
    {
        public bool BeaconEnabled;
        public List<string> BeaconFolders = new List<string>();
    }

    sealed class BeaconFeature : Feature
    {
        const int RequestBytes = 64 * 1024;
        const int MessageBytes = 16 * 1024;
        const int TextBytes = 1024;
        const int Folders = 12;
        const int MostProjects = 30;
        const int TalkLength = 30;
        static readonly TimeSpan LeftAfter = TimeSpan.FromMinutes(2);

        readonly DispatcherTimer throttle = new DispatcherTimer();
        readonly DispatcherTimer retry = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        readonly DispatcherTimer presence = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        CancellationTokenSource subscription;
        FileSystemWatcher endpoint;
        Dictionary<string, object> snapshot;
        string lastSent;
        string unavailable;
        string probed;
        DateTime probedAt = DateTime.MinValue;
        bool due;
        bool saidAtPc;
        string[] agents = new string[0];
        readonly LatticeWatch lattice;
        readonly Dictionary<string, string> roots = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public BeaconFeature(PhoneLink link) : base(link)
        {
            lattice = new LatticeWatch(link.OnUi, () =>
            {
                Publish();
                Notify();
            });
            link.On("beaconWatch", message =>
            {
                Watching = message.Bool("on");
                lastSent = null;
                Apply();
            });
            link.On("beaconDecide", Decide);
            link.On("beaconPrompt", Prompt);
            link.On("beaconAck", message =>
            {
                if (snapshot != null && Session(message) is string id) Relay(null, pipe => pipe.Acknowledge(id));
            });
            link.On("beaconDetail", Detail);
            link.On("beaconTalk", Talk);
            link.On("beaconContinue", Continue);
            link.On("beaconStart", StartSession);
            link.On("beaconInterrupt", Interrupt);
            link.On("beaconShow", ShowSession);
            link.Connected += () =>
            {
                lastSent = null;
                Publish();
            };
            link.SessionClosed += () =>
            {
                Watching = false;
                Apply();
            };
            throttle.Tick += (s, e) => Flush();
            retry.Tick += (s, e) =>
            {
                retry.Stop();
                Apply();
            };
            presence.Tick += (s, e) =>
            {
                if (snapshot != null && AtPc != saidAtPc) Publish();
            };
        }

        public bool Watching { get; private set; }

        public bool WithLattice => lattice.Takes("say");

        public bool LatticeNeedsNewerDuet => lattice.NeedsNewerDuet;

        public bool Enabled => Link.Settings.BeaconEnabled;

        public override bool Offered => Enabled;

        bool AtPc => !Link.DesktopLocked && PcInput.Idle() < LeftAfter;

        public string Reason
        {
            get
            {
                if (!Enabled) return "off";
                if (snapshot != null) return null;
                if (Watching) return unavailable;
                if (DateTime.UtcNow - probedAt > TimeSpan.FromSeconds(5))
                {
                    probed = BeaconPipe.Problem(BeaconPipe.Find());
                    probedAt = DateTime.UtcNow;
                }
                return probed;
            }
        }

        public override System.Windows.FrameworkElement CreateExtension() => new BeaconExtension(Link, this);

        public void SetEnabled(bool on)
        {
            Link.Settings.BeaconEnabled = on;
            Link.Settings.Save();
            Apply();
            Publish();
            Notify();
        }

        void Apply()
        {
            if (Enabled && Watching && Link.IsConnected)
            {
                if (subscription == null && !retry.IsEnabled) Subscribe();
                else Publish();
                return;
            }
            Stop();
            Publish();
            Notify();
        }

        void Subscribe()
        {
            var pipe = BeaconPipe.Find();
            unavailable = BeaconPipe.Problem(pipe);
            WatchEndpoint();
            if (unavailable != null)
            {
                snapshot = null;
                retry.Start();
                Publish();
                Notify();
                return;
            }
            agents = AgentLauncher.Agents;
            lattice.Follow();
            presence.Start();
            var mine = subscription = new CancellationTokenSource();
            pipe.Subscribe(state => Link.OnUi(() =>
            {
                if (subscription == mine) OnSnapshot(state);
            }), mine.Token).ContinueWith(ended => Link.OnUi(() =>
            {
                if (subscription != mine) return;
                if (ended.IsFaulted) Log.Write("beacon: the subscription ended (" + ended.Exception.GetBaseException().GetType().Name + ")");
                subscription = null;
                snapshot = null;
                unavailable = "not-running";
                retry.Start();
                Publish();
                Notify();
            }));
        }

        void WatchEndpoint()
        {
            if (endpoint != null || !Directory.Exists(BeaconPipe.Home)) return;
            endpoint = new FileSystemWatcher(BeaconPipe.Home, "endpoint") { NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.CreationTime };
            endpoint.Changed += (s, e) => Link.OnUi(Reconnect);
            endpoint.Created += (s, e) => Link.OnUi(Reconnect);
            endpoint.Renamed += (s, e) => Link.OnUi(Reconnect);
            endpoint.EnableRaisingEvents = true;
        }

        void Reconnect()
        {
            if (endpoint == null) return;
            subscription?.Cancel();
            subscription = null;
            retry.Stop();
            Apply();
        }

        void Stop()
        {
            subscription?.Cancel();
            subscription = null;
            retry.Stop();
            presence.Stop();
            endpoint?.Dispose();
            endpoint = null;
            lattice.Stop();
            roots.Clear();
            throttle.Stop();
            due = false;
            snapshot = null;
            unavailable = null;
        }

        void OnSnapshot(Dictionary<string, object> state)
        {
            var first = snapshot == null;
            snapshot = state;
            Remember(state);
            unavailable = null;
            Publish();
            if (first) Notify();
        }

        void Remember(Dictionary<string, object> state)
        {
            var current = Roots(Items(state, "sessions").Select(session => session.Str("cwd"))).ToList();
            var known = Roots(Link.Settings.BeaconFolders).ToList();
            var folders = current.Except(known, StringComparer.OrdinalIgnoreCase).Concat(known)
                .Where((folder, index) => index < Folders || current.Contains(folder, StringComparer.OrdinalIgnoreCase)).ToList();
            if (folders.SequenceEqual(Link.Settings.BeaconFolders)) return;
            Link.Settings.BeaconFolders = folders;
            Link.Settings.Save();
        }

        IEnumerable<string> Roots(IEnumerable<string> folders) => folders.Select(Root).Where(root => root != null).Distinct(StringComparer.OrdinalIgnoreCase);

        string Root(string folder)
        {
            if (folder == null) return null;
            if (!roots.TryGetValue(folder, out var root)) roots[folder] = root = FindRoot(folder);
            return root;
        }

        static string FindRoot(string folder)
        {
            if (!Directory.Exists(folder)) return null;
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            for (var at = new DirectoryInfo(folder); at != null && !at.FullName.Equals(home, StringComparison.OrdinalIgnoreCase); at = at.Parent)
                if (Directory.Exists(Path.Combine(at.FullName, ".git")) || File.Exists(Path.Combine(at.FullName, ".git"))) return at.FullName;
            return folder;
        }

        string[] Projects() => Roots(Link.Settings.BeaconFolders.Concat(lattice.Texts("folders"))).Take(MostProjects).ToArray();

        void Publish()
        {
            if (!Link.IsConnected) return;
            if (snapshot != null)
            {
                due = true;
                if (!throttle.IsEnabled) Flush();
                return;
            }
            var reason = Reason;
            if (reason == null && Watching) return;
            Send(Compact(Json.Message("beacon", "available", reason == null, "reason", reason)));
        }

        void Flush()
        {
            if (!due || snapshot == null)
            {
                throttle.Stop();
                return;
            }
            due = false;
            Send(Reduce(snapshot));
            throttle.Interval = TimeSpan.FromSeconds(Link.SavingData ? 3 : 0.5);
            throttle.Start();
        }

        void Send(Dictionary<string, object> message)
        {
            var json = Json.Write(message);
            if (json == lastSent) return;
            lastSent = json;
            Link.Send(message);
        }

        Dictionary<string, object> Reduce(Dictionary<string, object> state)
        {
            var pending = Items(state, "pending").Take(50).ToArray();
            var requested = new HashSet<string>(pending.Select(item => item.Str("session_id")));
            var lastUsed = DateTimeOffset.UtcNow.Subtract(PcInput.Idle()).ToUnixTimeMilliseconds();
            saidAtPc = AtPc;
            var sessions = Items(state, "sessions").Where(session => !session.Bool("dismissed") || requested.Contains(session.Str("session_id")))
                .OrderByDescending(session => requested.Contains(session.Str("session_id")))
                .ThenBy(session => session.Str("state") == "ended")
                .ThenByDescending(session => session.Long("last_event_ms"));
            return Compact(Json.Message("beacon", "available", true, "sessions", sessions.Take(50).Select(session => Compact(new Dictionary<string, object>
            {
                ["id"] = session.Str("session_id"),
                ["title"] = Fit(session.Str("display_title"), TextBytes),
                ["provider"] = Fit(session.Str("provider"), 64),
                ["model"] = Fit(session.Str("model"), 256),
                ["project"] = Fit(session.Str("project"), TextBytes),
                ["branch"] = Fit(session.Str("branch"), 256),
                ["lastEventMs"] = session.Long("last_event_ms"),
                ["state"] = session.Str("state"),
                ["activity"] = Fit(session.Str("activity"), TextBytes),
                ["lastMessage"] = Fit(session.Str("last_message_preview"), TextBytes),
                ["error"] = Fit(session.Str("last_error"), TextBytes),
                ["canWake"] = session.Bool("can_wake"),
                ["canPrompt"] = CanPrompt(session),
                ["canContinue"] = CanContinue(session) ? (object)true : null,
                ["canMessage"] = RunsInLattice(session) ? (object)true : null,
                ["canStop"] = CanStop(session) ? (object)true : null,
                ["canShow"] = InLattice(session) != null ? (object)true : null,
                ["background"] = session.TryGetValue("attended", out var attended) && false.Equals(attended) ? (object)true : null,
                ["dismissed"] = session.Bool("dismissed"),
                ["inView"] = session.Bool("in_view") ? (object)true : null,
                ["atPc"] = saidAtPc || EndedBefore(session, lastUsed) ? (object)true : null,
                ["tasksCreated"] = session.Int("tasks_created", 1, int.MaxValue),
                ["tasksCompleted"] = session.Int("tasks_completed", 0, int.MaxValue)
            })).ToArray(),
            "pending", pending.Select(Pending).ToArray(), "agents", agents.Union(StartsInLattice()).ToArray(), "folders", Projects(),
            "lattice", WithLattice ? (object)true : null, "limits", lattice.Items("limits").Take(8).Select(limit => new Dictionary<string, object>
            {
                ["name"] = Fit(limit.Str("name"), 128),
                ["windows"] = Items(limit, "windows").Take(6).Select(window => Compact(new Dictionary<string, object>
                {
                    ["name"] = Fit(window.Str("name"), 64),
                    ["used"] = window.TryGetValue("used", out var used) ? (object)(int)Math.Round(Convert.ToDouble(used)) : null,
                    ["resets"] = window.TryGetValue("resets", out var resets) ? resets : null
                })).ToArray()
            }).ToArray()));
        }

        static bool EndedBefore(Dictionary<string, object> session, long time)
        {
            var state = session.Str("state");
            return (state == "done" || state == "error") && session.Number("turn_ended_ms", 0, 1L << 53) <= time;
        }

        static Dictionary<string, object> Pending(Dictionary<string, object> pending)
        {
            var item = Compact(new Dictionary<string, object>
            {
                ["id"] = pending.Long("id"),
                ["sessionId"] = pending.Str("session_id"),
                ["kind"] = pending.Str("kind"),
                ["tool"] = Fit(pending.Str("tool_name"), 256),
                ["preview"] = Fit(pending.Str("preview"), TextBytes),
                ["cwd"] = Fit(pending.Str("cwd"), TextBytes),
                ["questions"] = pending.Str("kind") != "question" ? null : Questions(pending).Take(8).Select(question => new Dictionary<string, object>
                {
                    ["question"] = Fit(question.Str("question"), TextBytes),
                    ["options"] = Items(question, "options").Select(option => option.Str("label")).Where(label => label != null).Take(12).Select(label => Fit(label, 256)).ToArray(),
                    ["multi"] = question.Bool("multiSelect")
                }).ToArray(),
                ["createdMs"] = pending.Long("created_ms"),
                ["expiresMs"] = pending.Long("expires_ms")
            });
            if (pending.Str("plan") is string plan) item["plan"] = Fit(plan, RequestBytes - Size(item) - 16);
            return item;
        }

        public static IEnumerable<Dictionary<string, object>> Items(Dictionary<string, object> from, string key) =>
            from != null && from.TryGetValue(key, out var list) && list is object[] items ? items.OfType<Dictionary<string, object>>() : Enumerable.Empty<Dictionary<string, object>>();

        static IEnumerable<Dictionary<string, object>> Questions(Dictionary<string, object> pending) =>
            Items(pending.TryGetValue("tool_input", out var input) ? input as Dictionary<string, object> : null, "questions");

        public static Dictionary<string, object> Compact(Dictionary<string, object> fields)
        {
            foreach (var key in fields.Where(field => field.Value == null).Select(field => field.Key).ToList()) fields.Remove(key);
            return fields;
        }

        static int Size(object value) => Encoding.UTF8.GetByteCount(Json.Write(value));

        public static string Fit(string text, int bytes)
        {
            if (text == null) return null;
            var size = Size(text);
            if (size <= bytes || text.Length == 0) return text;
            var length = Math.Max(0, (int)((long)text.Length * bytes / size) - 1);
            if (length > 0 && char.IsHighSurrogate(text[length - 1])) length--;
            return Fit(text.Substring(0, length), bytes);
        }

        static int? RequestOf(Dictionary<string, object> message) => message.TryGetValue("request", out var request) && request is int number ? number : (int?)null;

        Dictionary<string, object> FindSession(Dictionary<string, object> message)
        {
            var id = message.TryGetValue("sessionId", out var given) ? given as string : null;
            return id == null ? null : Items(snapshot, "sessions").FirstOrDefault(session => session.Str("session_id") == id);
        }

        string Session(Dictionary<string, object> message) => FindSession(message)?.Str("session_id");

        static string IdOf(Dictionary<string, object> session)
        {
            var id = session.Str("session_id");
            return id.Substring(id.IndexOf(':') + 1);
        }

        Dictionary<string, object> InLattice(Dictionary<string, object> session) => lattice.Session(IdOf(session));

        bool RunsInLattice(Dictionary<string, object> session) => WithLattice && session.Str("state") != "ended" && InLattice(session)?.Bool("terminal") == true;

        bool ResumesInLattice(Dictionary<string, object> session) => lattice.Takes("text") && InLattice(session)?.Bool("resumable") == true;

        IEnumerable<string> StartsInLattice() => lattice.Takes("text") ? lattice.Texts("agents") : Enumerable.Empty<string>();

        bool CanStop(Dictionary<string, object> session)
        {
            var state = session.Str("state");
            return (state == "working" || state == "stalled") && lattice.Takes("interrupt") && RunsInLattice(session);
        }

        static bool CanPrompt(Dictionary<string, object> session)
        {
            var provider = session.Str("provider");
            if (provider != null && provider != "claude") return false;
            var state = session.Str("state");
            return state == "working" || state == "starting" || state == "stalled" || state?.StartsWith("needs_", StringComparison.Ordinal) == true
                || (session.Bool("can_wake") && (state == "idle" || state == "done" || state == "error"));
        }

        bool CanContinue(Dictionary<string, object> session)
        {
            var state = session.Str("state");
            return !CanPrompt(session) && (state == "idle" || state == "done" || state == "error" || state == "ended")
                && Root(session.Str("cwd")) != null && (agents.Contains(session.Str("provider") ?? "claude") || ResumesInLattice(session));
        }

        bool Blocked(int? request)
        {
            if (request == null) return true;
            var reason = !Enabled ? "off" : snapshot == null ? unavailable ?? "not-running" : null;
            if (reason != null) Refuse(request, reason);
            return reason != null;
        }

        void Refuse(int? request, string error)
        {
            if (request != null) Link.Send(Json.Message("beaconResult", "request", request, "ok", false, "error", error));
        }

        void Decide(Dictionary<string, object> message)
        {
            var request = RequestOf(message);
            if (Blocked(request)) return;
            if (!(message.TryGetValue("id", out var given) && (given is int || given is long)))
            {
                Refuse(request, "invalid");
                return;
            }
            var id = Convert.ToInt64(given);
            var pending = Items(snapshot, "pending").FirstOrDefault(item => item.Long("id") == id);
            var note = message.TryGetValue("message", out var written) ? written : null;
            if (pending == null)
            {
                Refuse(request, "unknown");
                return;
            }
            if (note != null && !(note is string text && text.Length <= 2000))
            {
                Refuse(request, "invalid");
                return;
            }
            Dictionary<string, object> decision;
            switch (message.Str("decision"))
            {
                case "allow":
                    decision = new Dictionary<string, object> { ["type"] = "allow" };
                    break;
                case "deny":
                    decision = Compact(new Dictionary<string, object> { ["type"] = "deny", ["message"] = note });
                    break;
                case "denyAndStop":
                    decision = Compact(new Dictionary<string, object> { ["type"] = "deny_and_stop", ["message"] = note });
                    break;
                case "answer":
                    var answers = Answers(pending, message);
                    if (answers == null)
                    {
                        Refuse(request, "invalid");
                        return;
                    }
                    decision = new Dictionary<string, object> { ["type"] = "answer", ["answers"] = answers };
                    break;
                default:
                    Refuse(request, "not-allowed");
                    return;
            }
            Relay(request, pipe => pipe.Decide(id, decision));
        }

        static Dictionary<string, object> Answers(Dictionary<string, object> pending, Dictionary<string, object> message)
        {
            if (pending.Str("kind") != "question" || !(message.TryGetValue("answers", out var given) && given is Dictionary<string, object> answers) || answers.Count == 0) return null;
            var questions = Questions(pending).Select(question => question.Str("question")).Where(question => question != null).ToList();
            var chosen = new Dictionary<string, object>();
            foreach (var answer in answers)
            {
                var question = questions.FirstOrDefault(asked => Fit(asked, TextBytes) == answer.Key);
                if (question == null || !(answer.Value is string label) || label.Length > 2000) return null;
                chosen[question] = label;
            }
            return chosen;
        }

        void Prompt(Dictionary<string, object> message)
        {
            var request = RequestOf(message);
            if (Blocked(request)) return;
            var session = FindSession(message);
            var text = message.TryGetValue("text", out var given) ? given as string : null;
            if (session == null) Refuse(request, "unknown");
            else if (string.IsNullOrWhiteSpace(text) || text.Length > 8000) Refuse(request, "invalid");
            else if (RunsInLattice(session)) AskLattice(request, pipe => pipe.Say(IdOf(session), text));
            else if (!CanPrompt(session)) Refuse(request, "prompt-unavailable");
            else Relay(request, pipe => pipe.QueuePrompt(session.Str("session_id"), text));
        }

        static string Text(Dictionary<string, object> message) =>
            message.TryGetValue("text", out var given) && given is string text && !string.IsNullOrWhiteSpace(text) && text.Length <= 8000 ? text : null;

        void Continue(Dictionary<string, object> message)
        {
            var request = RequestOf(message);
            if (Blocked(request)) return;
            var session = FindSession(message);
            var text = Text(message);
            if (session == null) Refuse(request, "unknown");
            else if (text == null) Refuse(request, "invalid");
            else if (RunsInLattice(session)) AskLattice(request, pipe => pipe.Say(IdOf(session), text));
            else if (!CanContinue(session)) Refuse(request, "prompt-unavailable");
            else if (ResumesInLattice(session)) AskLattice(request, pipe => pipe.Continue(IdOf(session), text));
            else Open(request, () => AgentLauncher.Continue(session.Str("provider") ?? "claude", session.Str("cwd"), IdOf(session), session.Str("transcript_path"), text));
        }

        void Interrupt(Dictionary<string, object> message)
        {
            var request = RequestOf(message);
            if (Blocked(request)) return;
            var session = FindSession(message);
            if (session == null) Refuse(request, "unknown");
            else if (!CanStop(session)) Refuse(request, "not-working");
            else AskLattice(request, pipe => pipe.Interrupt(IdOf(session)));
        }

        void ShowSession(Dictionary<string, object> message)
        {
            var request = RequestOf(message);
            if (Blocked(request)) return;
            var session = FindSession(message);
            if (session == null || InLattice(session) == null) Refuse(request, "unknown");
            else AskLattice(request, pipe => pipe.Show(IdOf(session)));
        }

        void AskLattice(int? request, Func<LatticePipe, Task<Dictionary<string, object>>> ask)
        {
            var pipe = LatticePipe.Find();
            if (pipe == null) Refuse(request, "not-running");
            else Answer(request, ask(pipe));
        }

        void StartSession(Dictionary<string, object> message)
        {
            var request = RequestOf(message);
            if (Blocked(request)) return;
            var agent = message.Str("agent");
            var folder = Projects().FirstOrDefault(known => known == message.Str("folder"));
            var text = Text(message);
            var inLattice = StartsInLattice().Contains(agent);
            if (text == null || folder == null || !inLattice && !agents.Contains(agent)) Refuse(request, "invalid");
            else if (!Directory.Exists(folder)) Refuse(request, "no-folder");
            else if (inLattice) AskLattice(request, pipe => pipe.Start(agent, folder, text));
            else Open(request, () => AgentLauncher.Start(agent, folder, text));
        }

        void Open(int? request, Action start)
        {
            try
            {
                start();
                Link.Send(Json.Message("beaconResult", "request", request, "ok", true));
            }
            catch (Exception error) when (error is IOException || error is System.ComponentModel.Win32Exception)
            {
                Log.Write("agent start: " + Log.Describe(error));
                Refuse(request, "not-started");
            }
        }

        void Talk(Dictionary<string, object> message)
        {
            var request = RequestOf(message);
            if (Blocked(request)) return;
            var session = FindSession(message);
            var path = session?.Str("transcript_path");
            if (!AgentTranscript.Readable(path))
            {
                Refuse(request, session == null ? "unknown" : "no-transcript");
                return;
            }
            var after = message.Number("after", 0, 1L << 53);
            var before = message.Number("before", 0, 1L << 53);
            Task.Run(() => after != null ? AgentTranscript.After(path, after.Value, TalkLength) : AgentTranscript.Before(path, before, TalkLength)).ContinueWith(read => Link.OnUi(() =>
            {
                if (read.IsFaulted)
                {
                    Log.Write("agent conversation: " + Log.Describe(read.Exception));
                    Refuse(request, "no-transcript");
                    return;
                }
                var talk = read.Result;
                Link.Send(Json.Message("beaconResult", "request", request, "ok", true, "entries", talk.Entries, "start", talk.Start, "end", talk.End, "fresh", talk.Fresh));
            }));
        }

        void Detail(Dictionary<string, object> message)
        {
            var request = RequestOf(message);
            if (Blocked(request)) return;
            var session = Session(message);
            if (session == null)
            {
                Refuse(request, "unknown");
                return;
            }
            Relay(request, pipe => pipe.Detail(session), (reply, result) =>
            {
                var detail = reply.TryGetValue("detail", out var given) ? given as Dictionary<string, object> : null;
                result["lastMessage"] = Fit(detail?.Str("last_message"), MessageBytes);
                result["tasks"] = Items(detail, "tasks").Take(100).Select(task => Compact(new Dictionary<string, object>
                {
                    ["subject"] = Fit(task.Str("subject"), 512),
                    ["done"] = task.Bool("done")
                })).ToArray();
                result["steps"] = Items(detail, "steps").Reverse().Take(100).Reverse().Select(step => Compact(new Dictionary<string, object>
                {
                    ["kind"] = step.Str("kind"),
                    ["label"] = Fit(step.Str("label"), 512),
                    ["status"] = step.Str("status"),
                    ["durationMs"] = step.TryGetValue("duration_ms", out var duration) && (duration is int || duration is long) ? (object)Convert.ToInt64(duration) : null
                })).ToArray();
            });
        }

        void Relay(int? request, Func<BeaconPipe, Task<Dictionary<string, object>>> ask, Action<Dictionary<string, object>, Dictionary<string, object>> fill = null)
        {
            var pipe = BeaconPipe.Find();
            if (BeaconPipe.Problem(pipe) is string problem)
            {
                Refuse(request, problem);
                return;
            }
            Answer(request, ask(pipe), fill);
        }

        void Answer(int? request, Task<Dictionary<string, object>> asking, Action<Dictionary<string, object>, Dictionary<string, object>> fill = null) => asking.ContinueWith(asked => Link.OnUi(() =>
        {
            if (asked.Status != TaskStatus.RanToCompletion)
            {
                var problem = asked.Exception?.GetBaseException();
                Log.Write("agents: a request failed (" + (problem?.GetType().Name ?? "timed out") + ")");
                Refuse(request, problem is TimeoutException ? "not-running" : "timeout");
                return;
            }
            if (request == null) return;
            var reply = asked.Result;
            var result = Json.Message("beaconResult", "request", request, "ok", reply.Bool("ok"), "error", Fit(reply.Str("error"), TextBytes));
            if (reply.Bool("ok")) fill?.Invoke(reply, result);
            Link.Send(Compact(result));
        }));

        public override void Shutdown() => Stop();
    }
}
