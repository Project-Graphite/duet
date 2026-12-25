using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace Duet
{
    partial class Settings
    {
        public List<string> Mods = new List<string>();
    }

    sealed class ModsFeature : Feature
    {
        public readonly PersonalMod[] Mods = PersonalMod.Installed();
        readonly DispatcherTimer viewing = new DispatcherTimer { Interval = TimeSpan.FromSeconds(10) };
        string sent;

        public ModsFeature(PhoneLink link) : base(link)
        {
            viewing.Tick += (s, e) => _ = TellViewing("30");
            link.Connected += () => sent = null;
            link.On("modsLook", message => Look());
            link.On("modPress", async message =>
            {
                if (!(message.Number("request", 1, long.MaxValue) is long request)) return;
                var pressed = Mods.SelectMany(mod => mod.Keys, Tuple.Create).FirstOrDefault(key => Named(key.Item1, key.Item2) == message.Str("key"));
                if (pressed == null) return;
                var answer = await Press(pressed.Item1, pressed.Item2);
                link.Send(Json.Message("modPressed", "request", request, "ok", answer?.Str("Say") != null, "text", answer?.Str("Say") ?? answer?.Str("Error")));
                Look();
            });
        }

        public override string Title => "Personal mods";

        public override System.Windows.FrameworkElement CreateSettingsSection() => Mods.Length == 0 ? null : new ModsSettings(Link, this);

        public bool Uses(PersonalMod mod) => mod.Problem == null && Link.Settings.Mods.Contains(mod.Id);

        public void Use(PersonalMod mod, bool on)
        {
            Link.Settings.Mods.Remove(mod.Id);
            if (on) Link.Settings.Mods.Add(mod.Id);
            Link.Settings.Save();
            Look();
            Notify();
        }

        public Task View(bool on)
        {
            viewing.IsEnabled = on;
            return TellViewing(on ? "30" : "0");
        }

        Task TellViewing(string seconds) => Task.WhenAll(Mods.Where(mod => Uses(mod) && mod.Viewing != null).Select(mod => mod.Ask(mod.Viewing, seconds)));

        static string Named(PersonalMod mod, ModKey key) => mod.Id + "." + key.Id;

        async Task<Dictionary<string, object>> Press(PersonalMod mod, ModKey key) => Uses(mod) ? await mod.Ask(mod.Press, key.Id) : null;

        public override IEnumerable<PaletteEntry> Search(string query) =>
            from mod in Mods
            where Uses(mod)
            let found = mod.Keys.Where(key => key.Title.IndexOf(query.Trim(), StringComparison.OrdinalIgnoreCase) >= 0).ToList()
            where found.Count > 0 && mod.Running
            from key in found
            select new PaletteEntry(key.Title, mod.Name, key.Glyph, async () =>
            {
                var answer = await Press(mod, key);
                if (answer?.Str("Say") is string said) ReportDone(key.Title, said);
                else ReportError(key.Title, answer?.Str("Error") ?? mod.Name + " did not answer");
            });

        async void Look()
        {
            var keys = await Task.WhenAll(Mods.Where(mod => Uses(mod) && mod.Keys.Length > 0).Select(async mod =>
            {
                var state = await mod.Ask(mod.State);
                return mod.Keys.Select(key => new { id = Named(mod, key), title = key.Title, icon = key.Icon, app = mod.Name, tile = key.Tile, running = state != null, on = state?.Bool(key.On) == true });
            }));
            var message = Json.Message("mods", "keys", keys.SelectMany(key => key).ToArray());
            var line = Json.Write(message);
            if (line != sent && Link.Send(message)) sent = line;
        }
    }
}