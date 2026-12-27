using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;

namespace Duet.E2E
{
    static class Workshop
    {
        public const string Id = "workshop";
        public const string Word = "mod";

        static readonly Encoding Utf8 = new UTF8Encoding(false);

        public static Dictionary<string, object> Written(string version = "1.2.0") => Json.Named("name", "Workshop",
            "about", "Shows the jobs on the bench of the test and rings when one is done.",
            "version", version,
            "author", "Duet E2E",
            "icon", "dashboard",
            "help", "The owner gets every ring.",
            "run", Path.GetFileName(Program),
            "arguments", new[] { Word },
            "keys", new object[] { Json.Named("id", "sharpen", "title", "Sharpen", "icon", "refresh", "on", "Sharp", "title_on", "Blunt again", "say", "sharpen the tools", "tile", true) },
            "widgets", new object[]
            {
                Json.Named("id", "jobs", "name", "Jobs", "about", "Every job on the bench", "icon", "clipboard", "page", true, "width", 4, "height", 4),
                Json.Named("id", "next", "name", "Next job", "about", "What to do now", "icon", "bell", "width", 4, "height", 2)
            },
            "settings", new object[]
            {
                Json.Named("key", "owner", "title", "Whose bench it is", "hint", "Sam"),
                Json.Named("key", "code", "title", "Code of the door", "ask", "secret"),
                Json.Named("key", "loud", "title", "Ring for every job", "ask", "switch"),
                Json.Named("key", "tools", "title", "Tools on the wall", "ask", "lines", "hint", "One in a line")
            },
            "reads", new[] { "phone", "media", "pc-screen" },
            "does", new[] { "open", "notify", "phone.notify", "phone.ring", "phone.send", "phone.clip", "terminal.run" });

        public static string Program => Assembly.GetExecutingAssembly().Location;

        public static string Shared => Environment.GetEnvironmentVariable("GRAPHITE_MODS");

        public static void Install(string folder, Dictionary<string, object> written)
        {
            Directory.CreateDirectory(folder);
            if (written.Str("run") == Path.GetFileName(Program)) File.Copy(Program, Path.Combine(folder, Path.GetFileName(Program)), true);
            File.WriteAllText(Path.Combine(folder, "mod.json"), Json.Write(written));
        }

        public static byte[] Pack(Dictionary<string, object> written, string program)
        {
            using (var packed = new MemoryStream())
            {
                using (var zip = new ZipArchive(packed, ZipArchiveMode.Create, true))
                {
                    using (var packedProgram = zip.CreateEntry(Path.GetFileName(program)).Open())
                    using (var file = File.OpenRead(program)) file.CopyTo(packedProgram);
                    using (var description = zip.CreateEntry("mod.json").Open())
                    {
                        var bytes = Utf8.GetBytes(Json.Write(written));
                        description.Write(bytes, 0, bytes.Length);
                    }
                }
                return packed.ToArray();
            }
        }

        public static List<Dictionary<string, object>> Heard(string source = "personal")
        {
            var file = Path.Combine(Shared, ".data", source, Id, "heard.txt");
            if (!File.Exists(file)) return new List<Dictionary<string, object>>();
            using (var reader = new StreamReader(new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite), Utf8))
                return reader.ReadToEnd().Split('\n').Where(line => line.EndsWith("}")).Select(Json.Read).ToList();
        }

        public static Dictionary<string, object> Sheet(string name, string second = "Oil the hinge") => Json.Named("title", "Sheet " + name, "about", "job/" + name, "rows", new object[]
        {
            Json.Named("id", "first", "title", "Cut the board", "press", Json.Named("cut", name)),
            Json.Named("id", "second", "title", second),
            Json.Named("text", "Mind your fingers", "as", "quiet")
        });

        static Dictionary<string, object> Jobs(string widget) => Json.Named("title", widget == "jobs" ? "Jobs" : "Next", "rows", new object[]
        {
            Json.Named("id", "a", "title", "Mend the chair", "sub", "Two legs", "open", Json.Named("sheet", "a")),
            Json.Named("id", "b", "title", "Paint the door", "value", "Half done", "bar", .5)
        });

        public static void Run()
        {
            var input = new StreamReader(Console.OpenStandardInput(), Utf8);
            var output = new StreamWriter(Console.OpenStandardOutput(), Utf8) { AutoFlush = true, NewLine = "\n" };
            void Say(object message)
            {
                lock (output) output.WriteLine(Json.Write(message).Replace("\\u003c", "<"));
            }
            string heard = null;
            var isSharp = false;
            var later = new HashSet<string>();
            var views = new[] { "jobs", "next" }.ToDictionary(widget => widget, widget => (object)Jobs(widget));
            string line;
            while ((line = input.ReadLine()) != null)
            {
                var said = Json.Read(line);
                if (said.Str("t") == "hello") heard = Path.Combine(Directory.CreateDirectory(said.Str("folder")).FullName, "heard.txt");
                using (var file = new FileStream(heard, FileMode.Append, FileAccess.Write, FileShare.ReadWrite))
                {
                    var bytes = Utf8.GetBytes(line + "\n");
                    file.Write(bytes, 0, bytes.Length);
                }
                if (said.Str("t") == "shown")
                    foreach (var widget in Mod.Texts(said, "widgets")) Say(Json.Message("show", "widget", widget, "view", views[widget]));
                if (said.Str("t") != "ask") continue;
                var with = said.TryGetValue("with", out var given) ? given as Dictionary<string, object> : null;
                object value = null;
                string error = null;
                switch (said.Str("what"))
                {
                    case "check":
                        error = ((Dictionary<string, object>)views["jobs"]).Str("problem");
                        value = "The bench is clear";
                        break;
                    case "key":
                        isSharp = !isSharp;
                        Say(Json.Message("state", "state", Json.Named("Sharp", isSharp)));
                        value = isSharp ? "The tools are sharp" : "The tools are blunt";
                        break;
                    case "open":
                        if (with.Str("sheet") == "gone") error = "That job is off the bench";
                        else value = Sheet(with.Str("sheet"));
                        break;
                    case "press":
                        foreach (var message in with.List("say"))
                        {
                            if (message.Str("t") == "show" && message.Str("widget") is string shown) views[shown] = message["view"];
                            Say(message);
                        }
                        if (with.Bool("crash")) Environment.Exit(3);
                        if (with.Str("busy") is string busy && later.Add(busy)) value = Json.Named("later", "The bench is taken");
                        else if (with.ContainsKey("answer")) value = with["answer"];
                        else if (with.Int("long") is int length) value = new string('x', length);
                        else if (said.Str("text") != null) value = "Wrote down " + said.Str("text");
                        break;
                    case "off":
                        break;
                    default:
                        error = "Workshop cannot do " + said.Str("what");
                        break;
                }
                Say(error == null ? Json.Message("answer", "id", said["id"], "value", value) : Json.Message("answer", "id", said["id"], "error", error));
            }
        }
    }
}