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
using System.Windows.Automation;
using System.Windows.Controls;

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

        async Task<Mod> ModIs(string id, string state, int seconds = 10)
        {
            Mod mod = null;
            await Until(id + " to be " + state, () => (mod = Of<ModsFeature>().Mods.SingleOrDefault(one => one.Id == id))?.State == state, seconds);
            return mod;
        }

        async Task SwitchMod(string id, bool on)
        {
            var feature = Of<ModsFeature>();
            await Until("the files of " + id + " to be read", () => !string.IsNullOrEmpty(feature.Mods.SingleOrDefault(one => one.Id == id)?.Fingerprint), 10);
            var answer = await feature.Turn(feature.Mods.Single(one => one.Id == id), on);
            Expect(answer.Error == null, id + " to be switched " + (on ? "on" : "off") + ", got " + answer.Error);
        }

        static Task DeleteMod(string folder) => Until("the program in " + folder + " to have ended", () =>
        {
            try
            {
                if (Directory.Exists(folder)) Directory.Delete(folder, true);
                return true;
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
            {
                return false;
            }
        }, 10);

        static string[] ModsOnInDuet()
        {
            var file = Path.Combine(Workshop.Shared, ".apps", "duet.json");
            return File.Exists(file) ? ((Dictionary<string, object>)Json.Read(File.ReadAllText(file))["mods"]).Where(mod => ((Dictionary<string, object>)mod.Value).Bool("on")).Select(mod => mod.Key.Substring(mod.Key.IndexOf('/') + 1)).ToArray() : new string[0];
        }

        static ModCard Card(MainWindow window, string name) =>
            Descendants<ModCard>(CurrentPage(window)).Single(card => AutomationProperties.GetName(OnCard(card, "Whole")) == name);

        static Button OnCard(ModCard card, string name) => Descendants<Button>(card).Single(button => button.Name == name);

        static string CardState(ModCard card)
        {
            var state = Descendants<ContentControl>(card).Single(one => one.Name == "State");
            return state.Visibility == Visibility.Visible ? (string)state.Content : null;
        }

        static string ModState(MainWindow window) => OnPage<UIElement>(window, "StateRow").Visibility == Visibility.Visible ? OnPage<TextBlock>(window, "ModState").Text : null;

        async Task CheckModSwitch()
        {
            var feature = Of<ModsFeature>();
            await ModIs("helper", "off");
            helper.Start();
            try
            {
                fakeSession.Write(Json.Message("modsLook"));
                Expect(!(await PcSent("no keys", message => message.Str("t") == "mods")).List("keys").Any(), "a mod to be off at first, even while its app runs");
                var unasked = await PressHelper(5, "lights");
                await feature.View(true);
                await feature.View(false);
                Expect(!unasked.Bool("ok") && helper.Asked.IsEmpty && !feature.Search("lights").Any(), "Duet to leave the app alone while its mod is off, got " + Json.Write(unasked) + " " + string.Join(", ", helper.Asked));

                var window = new MainWindow(link, features);
                try
                {
                    Navigate(window, "Mods");
                    var broken = Card(window, "elsewhere");
                    Expect(CardState(broken).Contains("http://localhost:") && (string)OnCard(broken, "Act").Content == "Open", "a mod for another computer to be refused with the reason, got " + CardState(broken));
                    Click(OnCard(broken, "Act"));
                    Expect(ModState(window) == CardState(broken) && !IsShown(window, "OnButton") && !IsShown(window, "OffButton"), "nothing to switch on for a mod that is refused");
                    Click(OnPage<Button>(window, "BackButton"));
                    var card = Card(window, "Helper");
                    Expect((string)OnCard(card, "Act").Content == "Switch on" && CardState(card) == null, "a mod that is off to offer only Switch on, got " + CardState(card));
                    Click(OnCard(card, "Act"));
                    var may = string.Join(" | ", Descendants<TextBlock>(OnPage<StackPanel>(window, "MayRows")).Select(text => text.Text));
                    Expect(OnPage<TextBlock>(window, "ModName").Text == "Helper" && may.Contains("Asks localhost:" + helper.Port + " on this PC") && may.Contains("When your phone looks at this PC's screen"), "the mod's page to say what it may do before it is on, got " + may);
                    Expect(IsShown(window, "OnButton") && ModsOnInDuet().Length == 0, "nothing to be on before the person says yes");
                    await Until("the button to switch it on", () => OnPage<Button>(window, "OnButton").IsEnabled, 10);
                    Click(OnPage<Button>(window, "OnButton"));
                    Expect((await HelperState()).Count == 3 && ModsOnInDuet().SequenceEqual(new[] { "helper" }), "the phone to learn at once that the mod is on, got " + string.Join(", ", ModsOnInDuet()));
                    await Until("the page to say that the mod is on", () => ModState(window) == "On", 5);
                    Click(OnPage<Button>(window, "OffButton"));
                    Expect(!(await PcSent("no keys again", message => message.Str("t") == "mods")).List("keys").Any(), "the phone to lose the keys of a mod that was switched off");
                    await ModIs("helper", "off");
                    await SwitchMod("helper", true);
                    await HelperState();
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
            Expect(!refused.Bool("ok") && refused.Str("text") == "Helper is not running" && helper.Asked.IsEmpty, "a press without the app to fail with the reason, got " + Json.Write(refused));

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

                Of<ModsFeature>().Search("every").ToList();
                await Until("Ctrl+K to know that the app runs", () => Of<ModsFeature>().Search("every").Any(), 5);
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
            await PhoneHome();
            Expect((await phone.ScreenAsync()).All(node => node.Text != "Everything off"), "no keys of a mod that is off");
            helper.Start();
            try
            {
                Expect(!await PhoneOffersModTile(), "no Quick Settings tile for a mod that is off");
                await SwitchMod("helper", true);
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
            await SwitchMod("helper", false);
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
