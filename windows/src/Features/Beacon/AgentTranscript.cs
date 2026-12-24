using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Duet
{
    sealed class AgentTalk
    {
        public readonly List<Dictionary<string, object>> Entries = new List<Dictionary<string, object>>();
        public long Start;
        public long End;
        public bool Fresh;
    }

    static class AgentTranscript
    {
        const int Window = 512 * 1024;
        const int Furthest = 32 * 1024 * 1024;
        const int LongestText = 16 * 1024;
        const string FollowUp = "The user sent this follow-up from Beacon: ";
        static readonly Regex Wrapping = new Regex(@"<(system-reminder|ide_[a-z_]+|task-notification|local-command-[a-z]+|user-prompt-submit-hook|environment_context|user_instructions)\b[^>]*>.*?</\1>", RegexOptions.Singleline);
        static readonly Regex Command = new Regex(@"^\s*(?:<command-message>.*?</command-message>\s*)?<command-name>(.*?)</command-name>(?:\s*<command-message>.*?</command-message>)?(?:\s*<command-args>(.*?)</command-args>)?", RegexOptions.Singleline);
        static readonly Regex Pasted = new Regex(@"</?pasted_content\b[^>]*>");

        public static bool Readable(string path) => path != null && path.EndsWith(".jsonl", StringComparison.OrdinalIgnoreCase) && File.Exists(path);

        public static AgentTalk Before(string path, long? before, int wanted)
        {
            using (var file = Open(path))
            {
                var end = Math.Min(before ?? file.Length, file.Length);
                for (var size = Window; ; size *= 4)
                {
                    var talk = Read(file, Math.Max(0, end - size), end, end > size);
                    if (talk.Start > 0 && size < Furthest && talk.Entries.Count(entry => entry.Str("role") != "tool") < wanted) continue;
                    var texts = talk.Entries.Where(entry => entry.Str("role") != "tool").ToList();
                    if (texts.Count > wanted)
                    {
                        talk.Start = (long)texts[texts.Count - wanted]["id"];
                        talk.Entries.RemoveAll(entry => (long)entry["id"] < talk.Start);
                    }
                    talk.Fresh = before == null;
                    return talk;
                }
            }
        }

        public static AgentTalk After(string path, long after, int wanted)
        {
            using (var file = Open(path))
                if (after <= file.Length && file.Length - after <= Window) return Read(file, after, file.Length, false);
            return Before(path, null, wanted);
        }

        static FileStream Open(string path) => new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);

        static AgentTalk Read(FileStream file, long start, long end, bool cut)
        {
            var bytes = new byte[end - start];
            file.Position = start;
            var filled = 0;
            for (int read; filled < bytes.Length && (read = file.Read(bytes, filled, bytes.Length - filled)) > 0;) filled += read;
            var at = cut ? Array.IndexOf(bytes, (byte)'\n', 0, filled) + 1 : 0;
            var talk = new AgentTalk { Start = start + at, End = start + at };
            for (int newline; at < filled && (newline = Array.IndexOf(bytes, (byte)'\n', at, filled - at)) >= 0; at = newline + 1)
            {
                talk.End = start + newline + 1;
                var line = Encoding.UTF8.GetString(bytes, at, newline - at);
                if (line.Contains("\"tool_result\"") || !line.Contains("\"assistant\"") && !line.Contains("\"user\"") && !line.Contains("_call\"")) continue;
                try
                {
                    Add(talk.Entries, Json.Read(line), start + at);
                }
                catch (Exception error) when (error is ArgumentException || error is InvalidOperationException)
                {
                    continue;
                }
            }
            return talk;
        }

        static void Add(List<Dictionary<string, object>> entries, Dictionary<string, object> line, long id)
        {
            var type = line?.Str("type");
            if (type == "user" || type == "assistant")
            {
                if (line.Bool("isSidechain") || line.Bool("isCompactSummary") || !(line.TryGetValue("message", out var inner) && inner is Dictionary<string, object> message)) return;
                var at = Time(line.Str("timestamp"));
                var automatic = line.Bool("isMeta");
                message.TryGetValue("content", out var content);
                if (content is string plain) AddText(entries, type, plain, id, at, automatic);
                foreach (var part in Parts(content))
                {
                    if (part.Str("type") == "text") AddText(entries, type, part.Str("text"), id, at, automatic);
                    else if (!automatic && part.Str("type") == "tool_use") AddTool(entries, Tool(part), id, at);
                }
                return;
            }
            if (type != "response_item" || !(line.TryGetValue("payload", out var body) && body is Dictionary<string, object> item)) return;
            var time = Time(line.Str("timestamp"));
            var role = item.Str("role");
            if (item.Str("type") == "message" && (role == "user" || role == "assistant"))
                AddText(entries, role, string.Join("\n", Parts(item.TryGetValue("content", out var parts) ? parts : null).Select(part => part.Str("text")).Where(text => text != null)), id, time);
            else if (item.Str("type")?.EndsWith("_call") == true) AddTool(entries, item.Str("name") ?? "Tool", id, time);
        }

        static IEnumerable<Dictionary<string, object>> Parts(object content) => (content as object[] ?? new object[0]).OfType<Dictionary<string, object>>();

        static void AddText(List<Dictionary<string, object>> entries, string role, string text, long id, long? at, bool automatic = false)
        {
            if (text == null) return;
            var sent = role == "user" ? Sent(text) : null;
            if (sent == null && automatic) return;
            if (sent != null) text = sent;
            else if (role == "user")
            {
                var command = Command.Match(text);
                text = command.Success ? command.Groups[1].Value.Trim() + " " + command.Groups[2].Value.Trim() : Pasted.Replace(Wrapping.Replace(text, ""), "");
                if (text.StartsWith("# AGENTS.md instructions")) return;
            }
            text = text.Trim();
            if (text.Length == 0) return;
            entries.Add(Entry(role == "user" ? "user" : "agent", BeaconFeature.Fit(text, LongestText), id, at));
        }

        static string Sent(string text)
        {
            var at = text.StartsWith("<") || text.StartsWith("Stop hook feedback") ? text.IndexOf(FollowUp, StringComparison.Ordinal) : -1;
            return at < 0 ? null : Regex.Replace(text.Substring(at + FollowUp.Length), @"\s*(</system-reminder>\s*)?$", "");
        }

        static void AddTool(List<Dictionary<string, object>> entries, string label, long id, long? at) => entries.Add(Entry("tool", BeaconFeature.Fit(label, 256), id, at));

        static Dictionary<string, object> Entry(string role, string text, long id, long? at) =>
            BeaconFeature.Compact(new Dictionary<string, object> { ["id"] = id, ["role"] = role, ["text"] = text, ["at"] = at });

        static string Tool(Dictionary<string, object> part)
        {
            var name = part.Str("name") ?? "Tool";
            var input = part.TryGetValue("input", out var given) ? given as Dictionary<string, object> : null;
            var about = input?.Str("description") ?? (input?.Str("file_path") is string path ? path.Substring(path.LastIndexOfAny(new[] { '\\', '/' }) + 1) : null);
            return string.IsNullOrWhiteSpace(about) ? name : name + ": " + about;
        }

        static long? Time(string stamp) => DateTimeOffset.TryParse(stamp, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal, out var time) ? time.ToUnixTimeMilliseconds() : (long?)null;
    }
}
