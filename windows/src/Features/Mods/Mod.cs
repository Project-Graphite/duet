using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Media;

namespace Duet
{
    sealed class ModKey
    {
        public readonly string Id;
        public readonly string Icon;
        public readonly bool Tile;
        public readonly bool On;
        public readonly string Title;
        readonly string[] names;

        public ModKey(Dictionary<string, object> written, bool on)
        {
            Id = written.Str("id");
            Icon = written.Str("icon");
            Tile = written.Bool("tile");
            On = on;
            names = new[] { written.Str("title"), written.Str("title_on"), written.Str("say") }.Where(name => name != null).ToArray();
            Title = on && written.Str("title_on") is string lit ? lit : names[0];
        }

        public bool Matches(string query) => names.Any(name => name.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0);
    }

    sealed class Mod
    {
        readonly Dictionary<string, object> written;

        public Mod(Dictionary<string, object> written, Dictionary<string, object> lights)
        {
            this.written = written;
            Keys = written.List("keys").Select(key => new ModKey(key, lights != null && lights.Bool(key.Str("id")))).ToArray();
        }

        public ModKey[] Keys { get; }
        public string Id => written.Str("id");
        public string Name => written.Str("name");
        public string About => written.Str("about");
        public string Version => written.Str("version");
        public string Author => written.Str("author");
        public string Icon => written.Str("icon");
        public string Homepage => written.Str("homepage");
        public string GetFrom => written.Str("get");
        public string Help => written.Str("help");
        public bool Personal => written.Str("kind") == "personal";
        public string Source => written.Str("source");
        public string Folder => written.Str("folder");
        public bool On => written.Bool("on");
        public string State => written.Str("state");
        public string Words => written.Str("words");
        public object Widgets => written["widgets"];
        public IEnumerable<Dictionary<string, object>> WidgetList => written.List("widgets");
        public IEnumerable<Dictionary<string, object>> Settings => written.List("settings");
        public string Runs => Asks.Str("runs");
        public IEnumerable<string> Reads => Texts(Asks, "reads").Concat(Viewing == null ? new string[0] : new[] { "when your phone looks at this PC's screen" });
        public IEnumerable<string> Does => Texts(Asks, "does");
        public string Fingerprint => written.Str("fingerprint");
        public string Newer => written.Str("newer");
        public string Viewing => ((Dictionary<string, object>)written["more"]).Str("viewing");
        public bool Coming => string.IsNullOrEmpty(Folder);
        public string StateText => !string.IsNullOrEmpty(Words) ? Words : State == "ready" ? "On" : null;
        public string Tone => State == "ready" ? "Positive" : State == "trouble" ? "Danger" : State == "setup" || State == "absent" ? "Warning" : "TextMuted";
        public string Shape => Json.Write(new[] { Id, Source, On, written["asks"], written["more"], written["keys"], written["widgets"], written["version"] });

        Dictionary<string, object> Asks => (Dictionary<string, object>)written["asks"];

        public static IEnumerable<string> Texts(Dictionary<string, object> from, string key) =>
            from.TryGetValue(key, out var texts) && texts is object[] all ? all.OfType<string>() : Enumerable.Empty<string>();
    }

    sealed class ModOffer
    {
        readonly Dictionary<string, object> written;

        public ModOffer(Dictionary<string, object> written)
        {
            this.written = written;
        }

        public string Id => written.Str("id");
        public string Name => written.Str("name");
        public string About => written.Str("about");
        public string Version => written.Str("version");
        public string Author => written.Str("author");
        public string Icon => written.Str("icon");
        public string Homepage => written.Str("homepage");
        public string Source => written.Str("source");
        public string Ticket => written.Str("ticket");
        public string Why => written.Str("why");
        public bool Fits => written.Bool("fits");
        public long Size => written.Long("size");
        public bool Runs => Asks?.Bool("runs") == true;
        public string Shape => Json.Write(written.Where(one => one.Key != "getting" && one.Key != "here"));
        public IEnumerable<string> Reads => Asks == null ? Enumerable.Empty<string>() : Mod.Texts(Asks, "reads");
        public IEnumerable<string> Does => Asks == null ? Enumerable.Empty<string>() : Mod.Texts(Asks, "does");
        public IEnumerable<string> Secrets => Asks == null ? Enumerable.Empty<string>() : Mod.Texts(Asks, "secrets").Select(key => key.Replace('-', ' ').Replace('_', ' '));
        public IEnumerable<string> Shows => Mod.Texts(written, "shows");
        public double? Getting => written.TryGetValue("getting", out var getting) && getting != null ? (double?)Convert.ToDouble(getting) : null;

        Dictionary<string, object> Asks => written.TryGetValue("asks", out var asks) ? asks as Dictionary<string, object> : null;
    }

    static class ModIcon
    {
        public static Geometry Of(string name) =>
            Design.Shared["Icon." + string.Concat((name ?? "").Split('-').Where(part => part.Length > 0).Select(part => char.ToUpperInvariant(part[0]) + part.Substring(1)))] as Geometry ?? (Geometry)Design.Shared["Icon.Puzzle"];
    }

    sealed class ModTopic
    {
        public readonly string Id;
        public readonly string About;
        public readonly Feature From;
        public readonly Func<object> Read;

        public ModTopic(string id, string about, Feature from, Func<object> read)
        {
            Id = id;
            About = about;
            From = from;
            Read = read;
        }
    }

    sealed class ModAct
    {
        public readonly string Id;
        public readonly string About;
        public readonly Feature Through;
        public readonly Func<Mod, Dictionary<string, object>, string> Run;

        public ModAct(string id, string about, Feature through, Func<Mod, Dictionary<string, object>, string> run)
        {
            Id = id;
            About = about;
            Through = through;
            Run = run;
        }

        public Func<Dictionary<string, object>, string> Question { get; set; }
    }
}
