using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Threading;

namespace Duet
{
    partial class Settings
    {
        public bool StagehandEnabled;

        partial void Upgrade(string saved)
        {
            if (!saved.Contains("\"StagehandEnabled\"")) StagehandEnabled = StagehandFeature.Installed;
        }
    }

    sealed class StagehandFeature : Feature
    {
        public const int Port = 47820;

        static readonly Dictionary<string, Tuple<string, string>> Shortcuts = new Dictionary<string, Tuple<string, string>>
        {
            ["lights"] = Tuple.Create("Lights", "Bulb"), ["screens"] = Tuple.Create("Screens", "Monitor"), ["everything"] = Tuple.Create("Everything off", "Power")
        };

        readonly int port;
        readonly DispatcherTimer viewing = new DispatcherTimer { Interval = TimeSpan.FromSeconds(10) };
        string sent;

        public StagehandFeature(PhoneLink link, int port) : base(link)
        {
            this.port = port;
            viewing.Tick += (s, e) => _ = Ask("viewing", "30");
            link.Connected += () => sent = null;
            link.On("stagehandLook", message => Look());
            link.On("stagehandPress", async message =>
            {
                if (!(message.Number("request", 1, long.MaxValue) is long request) || !Shortcuts.ContainsKey(message.Str("name") ?? "")) return;
                var answer = await Ask("shortcut", message.Str("name"));
                link.Send(Json.Message("stagehandResult", "request", request, "ok", answer?.Str("Say") != null, "text", answer?.Str("Say") ?? answer?.Str("Error")));
                Look();
            });
        }

        public override string Title => "Stagehand";

        public static bool Installed => File.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Stagehand", "Stagehand.exe"));

        public bool Enabled => Link.Settings.StagehandEnabled;

        public bool Running => Enabled && IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Any(listener => listener.Port == port);

        public override System.Windows.FrameworkElement CreateSettingsSection() => Installed || Enabled ? new StagehandSettings(Link, this) : null;

        public void SetEnabled(bool on)
        {
            Link.Settings.StagehandEnabled = on;
            Link.Settings.Save();
            Look();
            Notify();
        }

        public Task View(bool on)
        {
            viewing.IsEnabled = on;
            return Ask("viewing", on ? "30" : "0");
        }

        public override IEnumerable<PaletteEntry> Search(string query)
        {
            var found = Shortcuts.Where(shortcut => shortcut.Value.Item1.IndexOf(query.Trim(), StringComparison.OrdinalIgnoreCase) >= 0).ToList();
            return found.Count == 0 || !Running ? Enumerable.Empty<PaletteEntry>()
                : found.Select(shortcut => new PaletteEntry(shortcut.Value.Item1, "", (Geometry)Design.Shared["Icon." + shortcut.Value.Item2], async () =>
                {
                    var answer = await Ask("shortcut", shortcut.Key);
                    if (answer?.Str("Say") is string said) ReportDone(shortcut.Value.Item1, said);
                    else ReportError(shortcut.Value.Item1, answer?.Str("Error") ?? "Stagehand did not answer");
                }));
        }

        async void Look()
        {
            var state = await Ask("shortcuts");
            var message = state == null ? Json.Message("stagehand", "on", Enabled, "running", false)
                : Json.Message("stagehand", "on", true, "running", true, "lights", state.Bool("Lights"), "screens", state.Bool("Screens"), "everythingOff", state.Bool("EverythingOff"));
            var line = Json.Write(message);
            if (line != sent && Link.Send(message)) sent = line;
        }

        async Task<Dictionary<string, object>> Ask(string path, string body = null)
        {
            if (!Running) return null;
            try
            {
                var request = (HttpWebRequest)WebRequest.Create("http://localhost:" + port + "/" + path);
                request.Proxy = null;
                using (new Timer(_ => request.Abort(), null, 20000, Timeout.Infinite))
                {
                    if (body != null)
                    {
                        request.Method = "POST";
                        var bytes = Encoding.UTF8.GetBytes(body);
                        using (var sending = await request.GetRequestStreamAsync()) sending.Write(bytes, 0, bytes.Length);
                    }
                    using (var response = await request.GetResponseAsync())
                    using (var reader = new StreamReader(response.GetResponseStream(), Encoding.UTF8)) return Json.Read(await reader.ReadToEndAsync());
                }
            }
            catch (Exception error) when (error is WebException || error is IOException || error is ArgumentException)
            {
                Log.Write("Stagehand " + path + ": " + Log.Describe(error));
                return null;
            }
        }
    }
}
