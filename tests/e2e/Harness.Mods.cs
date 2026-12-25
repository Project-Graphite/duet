using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace Duet.E2E
{
    sealed partial class Harness
    {
        readonly FakeHelper helper = new FakeHelper();

        sealed class FakeHelper
        {
            public readonly int Port;
            public readonly ConcurrentQueue<string> Asked = new ConcurrentQueue<string>();
            public volatile bool Lights = true, Screens = true, EverythingOff, KnowsViewing = true;
            HttpListener listener;

            public FakeHelper()
            {
                var free = new TcpListener(IPAddress.Loopback, 0);
                free.Start();
                Port = ((IPEndPoint)free.LocalEndpoint).Port;
                free.Stop();
            }

            public void Install()
            {
                void Mod(string id, object written)
                {
                    var folder = Directory.CreateDirectory(Path.Combine(Log.DataDir, "mods", id)).FullName;
                    File.WriteAllText(Path.Combine(folder, "mod.json"), Json.Write(written));
                }
                Mod("helper", new
                {
                    name = "Helper",
                    about = "Turns the lights and screens of the test off and on.",
                    address = "http://localhost:" + Port,
                    state = "shortcuts",
                    press = "shortcut",
                    viewing = "viewing",
                    keys = new object[]
                    {
                        new { id = "lights", title = "Lights", icon = "bulb", on = "Lights" },
                        new { id = "screens", title = "Screens", icon = "monitor", on = "Screens" },
                        new { id = "everything", title = "Everything off", icon = "power", on = "EverythingOff", tile = true }
                    }
                });
                Mod("elsewhere", new { name = "Elsewhere", about = "Asks for another computer.", address = "http://example.com:80" });
            }

            public void Start()
            {
                listener = new HttpListener();
                listener.Prefixes.Add("http://localhost:" + Port + "/");
                listener.Start();
                Task.Run(Serve);
            }

            public void Stop() => listener.Close();

            async Task Serve()
            {
                var serving = listener;
                while (true)
                {
                    HttpListenerContext context;
                    try
                    {
                        context = await serving.GetContextAsync();
                    }
                    catch (Exception error) when (error is HttpListenerException || error is ObjectDisposedException)
                    {
                        return;
                    }
                    string body;
                    using (var reader = new StreamReader(context.Request.InputStream, Encoding.UTF8)) body = reader.ReadToEnd();
                    var answer = context.Request.Headers["Origin"] == null ? Answer(context.Request.HttpMethod + " " + context.Request.Url.AbsolutePath, body) : null;
                    context.Response.StatusCode = answer == null ? 404 : 200;
                    if (answer != null)
                    {
                        var bytes = Encoding.UTF8.GetBytes(Json.Write(answer));
                        context.Response.OutputStream.Write(bytes, 0, bytes.Length);
                    }
                    context.Response.Close();
                }
            }

            object Answer(string route, string body)
            {
                if (route != "GET /shortcuts") Asked.Enqueue(route.Substring(route.IndexOf('/') + 1) + " " + body);
                if (route == "POST /shortcut" && body == "screens") return new { Error = "The case did not answer" };
                if (route == "POST /shortcut" && body == "lights")
                {
                    Lights = !Lights;
                    return new { Say = "The lights are " + (Lights ? "on" : "off") };
                }
                if (route == "POST /shortcut" && body == "everything")
                {
                    Lights = Screens = !(EverythingOff = true);
                    return new { Say = "Everything is off until you touch the PC" };
                }
                return route == "GET /shortcuts" || (route == "POST /viewing" && KnowsViewing) ? new { Lights, Screens, EverythingOff } : null;
            }
        }

        async Task<Dictionary<string, bool>> HelperState(bool running = true) =>
            (await PcSent("the helper's keys", message => message.Str("t") == "mods" && message.List("keys").Any() && message.List("keys").All(key => key.Bool("running") == running))).List("keys").ToDictionary(key => key.Str("id"), key => key.Bool("on"));

        async Task<Dictionary<string, object>> PressHelper(long request, string key)
        {
            fakeSession.Write(Json.Message("modPress", "request", request, "key", "helper." + key));
            var result = await PcSent("the answer to " + key, message => message.Str("t") == "modPressed");
            Expect(result.Long("request") == request, "the answer to request " + request + ", got " + Json.Write(result));
            return result;
        }

        async Task CheckModSwitch()
        {
            var feature = Of<ModsFeature>();
            var mod = feature.Mods.Single(one => one.Id == "helper");
            helper.Start();
            try
            {
                fakeSession.Write(Json.Message("modsLook"));
                Expect(!feature.Uses(mod) && !(await PcSent("no keys", message => message.Str("t") == "mods")).List("keys").Any(), "a mod to be off at first, even while its app runs");
                var unasked = await PressHelper(5, "lights");
                await feature.View(true);
                await feature.View(false);
                Expect(!unasked.Bool("ok") && helper.Asked.IsEmpty && !feature.Search("lights").Any(), "Duet to leave the app alone while its mod is off");

                link.Settings.Mods.Add("helper");
                var window = new MainWindow(link, features);
                try
                {
                    Navigate(window, "Settings");
                    var index = Array.IndexOf(feature.Mods, mod);
                    var toggle = OnPage<ToggleButton>(window, "Mod" + index);
                    var line = OnPage<TextBlock>(window, "ModState" + index);
                    Expect(toggle.IsChecked == true && (string)toggle.Content == "Helper" && line.Text == "Helper is running", "Settings to say that the mod's app is running, got " + line.Text);
                    var broken = OnPage<TextBlock>(window, "ModState" + (1 - index)).Text;
                    Expect(!OnPage<ToggleButton>(window, "Mod" + (1 - index)).IsEnabled && broken.Contains("http://localhost:"), "a mod for another computer to be refused with the reason, got " + broken);
                    Flip(toggle, false);
                    Expect(!Settings.Load().Mods.Any() && line.Visibility == Visibility.Collapsed, "the switch to turn the mod off and save it");
                    Flip(toggle, true);
                    Expect((await HelperState()).Count == 3 && Settings.Load().Mods.Single() == "helper", "the phone to learn at once that the mod is on");
                    OnPage<Expander>(window, "MoreOptions").IsExpanded = true;
                    Snapshot(window, "mod-switch");
                }
                finally
                {
                    window.Close();
                }
            }
            finally
            {
                helper.Stop();
            }
        }

        async Task FakeMods()
        {
            await CheckModSwitch();
            fakeSession.Write(Json.Message("modsLook"));
            Expect(!(await HelperState(false)).Values.Any(on => on), "the phone to keep the mod's keys while its app is closed");
            var refused = await PressHelper(1, "lights");
            Expect(!refused.Bool("ok") && refused.Str("text") == null && helper.Asked.IsEmpty, "a press without the app to fail, got " + Json.Write(refused));

            helper.Start();
            try
            {
                fakeSession.Write(Json.Message("modsLook"));
                var state = await HelperState();
                Expect(state["helper.lights"] && state["helper.screens"] && !state["helper.everything"], "the lights and screens to be on, got " + Json.Write(state));
                fakeSession.Write(Json.Message("modsLook"));
                await PcSendsNo("mods", 700);

                var lights = await PressHelper(2, "lights");
                Expect(lights.Bool("ok") && lights.Str("text") == "The lights are off", "the lights to go off, got " + Json.Write(lights));
                Expect(!(await HelperState())["helper.lights"], "the phone to learn that the lights are off");
                var screens = await PressHelper(3, "screens");
                Expect(!screens.Bool("ok") && screens.Str("text") == "The case did not answer", "the app's own error to reach the phone, got " + Json.Write(screens));
                foreach (var wrong in new object[] { "helper.shutdown", "lights", "", null, 4 }) fakeSession.Write(Json.Message("modPress", "request", 4, "key", wrong));
                fakeSession.Write(Json.Message("modPress", "key", "helper.lights"));
                await PcSendsNo("modPressed", 700);
                Expect(helper.Asked.SequenceEqual(new[] { "shortcut lights", "shortcut screens" }), "only real keys to reach the app, got " + string.Join(", ", helper.Asked));

                var found = Of<ModsFeature>().Search("every").Single();
                Expect(found.Title == "Everything off" && found.Detail == "Helper", "Ctrl+K to find Everything off, got " + found.Title);
                found.Open();
                await Until("the palette to press Everything off", () => helper.EverythingOff, 5);
                Expect(!Of<ModsFeature>().Search("ring phone").Any(), "nothing of a mod for an unrelated search");
                await CheckViewingInTheDark();
            }
            finally
            {
                helper.Stop();
            }
            fakeSession.Write(Json.Message("modsLook"));
            await HelperState(false);
            Expect(!Of<ModsFeature>().Search("lights").Any(), "Ctrl+K to leave a mod out while its app is closed");
        }

        async Task<bool> PhoneOffersModTile() =>
            (await phone.ShellAsync("pm query-services --components -a android.service.quicksettings.action.QS_TILE")).Contains(Phone.Package + "/.link.ModTileService");

        async Task PhoneMods()
        {
            var feature = Of<ModsFeature>();
            var mod = feature.Mods.Single(one => one.Id == "helper");
            await PhoneHome();
            Expect((await phone.ScreenAsync()).All(node => node.Text != "Everything off"), "no keys of a mod that is off");
            helper.Start();
            try
            {
                Expect(!await PhoneOffersModTile(), "no Quick Settings tile for a mod that is off");
                feature.Use(mod, true);
                await phone.WaitForAsync("the mod's keys once its app runs", node => node.Text == "Everything off", 15);
                await phone.TapAsync("Lights");
                await phone.WaitForAsync("what the app did", node => node.Text == "The lights are off", 10);
                await SnapshotPhone("mod-keys");
                await phone.TapAsync("Everything off");
                await Until("Everything off to reach the app", () => helper.EverythingOff, 10);
                Expect(helper.Asked.SequenceEqual(new[] { "shortcut lights", "shortcut everything" }), "one press for each tap, got " + string.Join(", ", helper.Asked));
                Expect(await PhoneOffersModTile(), "the Quick Settings tile once the switch is on");
            }
            finally
            {
                helper.Stop();
            }
            await phone.WaitUntilGoneAsync("the keys after the app closed", node => node.Text == "Everything off", 15);
            Expect(await PhoneOffersModTile(), "the Quick Settings tile to stay while the app is closed");
            feature.Use(mod, false);
            for (var deadline = DateTime.UtcNow.AddSeconds(10); await PhoneOffersModTile();)
            {
                Expect(DateTime.UtcNow < deadline, "the Quick Settings tile to go with the switch");
                await Task.Delay(500);
            }
        }

        async Task CheckViewingInTheDark()
        {
            var screen = Of<PcScreenFeature>();
            screen.Fps.Set("auto");
            screen.SetEnabled(true);
            await PcState();
            string[] Viewing() => helper.Asked.Where(asked => asked.StartsWith("viewing")).ToArray();
            string[] toldAtStart = null;
            pcScreenHost.Starting = () => toldAtStart = Viewing();
            using (var stream = await OpenPcCapture(1))
            {
                pcScreenHost.Starting = null;
                Expect(toldAtStart.SequenceEqual(new[] { "viewing 30" }), "the app to know about the viewer before the capture wakes the displays, got " + string.Join(", ", toldAtStart));
                await Until("the app to be told again that someone is viewing", () => Viewing().Length == 2, 12);
                fakeSession.Write(PcRequest(1, false));
                await PcState(1);
                await Until("the app to be told that the viewing ended", () => Viewing().Last() == "viewing 0", 5);
            }
            helper.KnowsViewing = false;
            using (var stream = await OpenPcCapture(2))
            {
                fakeSession.Write(PcRequest(2, false));
                await PcState(2);
            }
            screen.SetEnabled(false);
            await PcState();
        }
    }
}
