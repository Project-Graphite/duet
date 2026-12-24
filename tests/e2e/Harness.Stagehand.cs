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
        readonly FakeStagehand stagehand = new FakeStagehand();

        sealed class FakeStagehand
        {
            public readonly int Port;
            public readonly ConcurrentQueue<string> Asked = new ConcurrentQueue<string>();
            public volatile bool Lights = true, Screens = true, EverythingOff, KnowsViewing = true;
            HttpListener listener;

            public FakeStagehand()
            {
                var free = new TcpListener(IPAddress.Loopback, 0);
                free.Start();
                Port = ((IPEndPoint)free.LocalEndpoint).Port;
                free.Stop();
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

        async Task<Dictionary<string, object>> StagehandState(bool running = true) =>
            await PcSent("Stagehand's state", message => message.Str("t") == "stagehand" && message.Bool("running") == running);

        async Task<Dictionary<string, object>> PressStagehand(long request, string name)
        {
            fakeSession.Write(Json.Message("stagehandPress", "request", request, "name", name));
            var result = await PcSent("the answer to " + name, message => message.Str("t") == "stagehandResult");
            Expect(result.Long("request") == request, "the answer to request " + request + ", got " + Json.Write(result));
            return result;
        }

        async Task CheckStagehandSwitch()
        {
            var feature = Of<StagehandFeature>();
            stagehand.Start();
            try
            {
                fakeSession.Write(Json.Message("stagehandLook"));
                Expect(!feature.Enabled && !(await StagehandState(false)).Bool("on"), "Stagehand to be off at first, even while it runs");
                var unasked = await PressStagehand(5, "lights");
                await feature.View(true);
                await feature.View(false);
                Expect(!unasked.Bool("ok") && stagehand.Asked.IsEmpty && !feature.Search("lights").Any(), "Duet to leave Stagehand alone while its switch is off");

                link.Settings.StagehandEnabled = true;
                var window = new MainWindow(link, features);
                try
                {
                    Navigate(window, "Settings");
                    var toggle = OnPage<ToggleButton>(window, "StagehandSwitch");
                    var line = OnPage<TextBlock>(window, "StagehandState");
                    Expect(toggle.IsChecked == true && line.Text == "Stagehand is running", "Settings to say that Stagehand is running, got " + line.Text);
                    Flip(toggle, false);
                    Expect(!Settings.Load().StagehandEnabled && line.Visibility == Visibility.Collapsed, "the switch to turn Stagehand off and save it");
                    Flip(toggle, true);
                    Expect((await StagehandState()).Bool("on") && Settings.Load().StagehandEnabled, "the phone to learn at once that Stagehand is on");
                    OnPage<Expander>(window, "MoreOptions").IsExpanded = true;
                    Snapshot(window, "stagehand-switch");
                }
                finally
                {
                    window.Close();
                }
            }
            finally
            {
                stagehand.Stop();
            }
        }

        async Task FakeStagehandScenario()
        {
            await CheckStagehandSwitch();
            fakeSession.Write(Json.Message("stagehandLook"));
            Expect((await StagehandState(false)).Bool("on"), "the phone to know that Stagehand is on while it is closed");
            var refused = await PressStagehand(1, "lights");
            Expect(!refused.Bool("ok") && refused.Str("text") == null && stagehand.Asked.IsEmpty, "a press without Stagehand to fail, got " + Json.Write(refused));

            stagehand.Start();
            try
            {
                fakeSession.Write(Json.Message("stagehandLook"));
                var state = await StagehandState();
                Expect(state.Bool("lights") && state.Bool("screens") && !state.Bool("everythingOff"), "the lights and screens to be on, got " + Json.Write(state));
                fakeSession.Write(Json.Message("stagehandLook"));
                await PcSendsNo("stagehand", 700);

                var lights = await PressStagehand(2, "lights");
                Expect(lights.Bool("ok") && lights.Str("text") == "The lights are off", "the lights to go off, got " + Json.Write(lights));
                Expect(!(await StagehandState()).Bool("lights"), "the phone to learn that the lights are off");
                var screens = await PressStagehand(3, "screens");
                Expect(!screens.Bool("ok") && screens.Str("text") == "The case did not answer", "Stagehand's own error to reach the phone, got " + Json.Write(screens));
                foreach (var wrong in new object[] { "shutdown", "", null, 4 }) fakeSession.Write(Json.Message("stagehandPress", "request", 4, "name", wrong));
                fakeSession.Write(Json.Message("stagehandPress", "name", "lights"));
                await PcSendsNo("stagehandResult", 700);
                Expect(stagehand.Asked.SequenceEqual(new[] { "shortcut lights", "shortcut screens" }), "only real shortcuts to reach Stagehand, got " + string.Join(", ", stagehand.Asked));

                var found = Of<StagehandFeature>().Search("every").Single();
                Expect(found.Title == "Everything off", "Ctrl+K to find Everything off, got " + found.Title);
                found.Open();
                await Until("the palette to press Everything off", () => stagehand.EverythingOff, 5);
                Expect(!Of<StagehandFeature>().Search("ring phone").Any(), "nothing of Stagehand for an unrelated search");
                await CheckViewingInTheDark();
            }
            finally
            {
                stagehand.Stop();
            }
            fakeSession.Write(Json.Message("stagehandLook"));
            await StagehandState(false);
            Expect(!Of<StagehandFeature>().Search("lights").Any(), "Ctrl+K to leave Stagehand out while it is closed");
        }

        async Task<bool> PhoneOffersEverythingOff() =>
            (await phone.ShellAsync("pm query-services --components -a android.service.quicksettings.action.QS_TILE")).Contains(Phone.Package + "/.link.EverythingOffTileService");

        async Task PhoneStagehand()
        {
            await PhoneHome();
            Expect((await phone.ScreenAsync()).All(node => node.Text != "Everything off"), "no Stagehand tiles while it is closed");
            stagehand.Start();
            try
            {
                Expect(!await PhoneOffersEverythingOff(), "no Quick Settings tile for Stagehand while its switch is off");
                Of<StagehandFeature>().SetEnabled(true);
                await phone.WaitForAsync("the Stagehand tiles once it runs", node => node.Text == "Everything off", 15);
                await phone.TapAsync("Lights");
                await phone.WaitForAsync("what Stagehand did", node => node.Text == "The lights are off", 10);
                await SnapshotPhone("stagehand-tiles");
                await phone.TapAsync("Everything off");
                await Until("Everything off to reach Stagehand", () => stagehand.EverythingOff, 10);
                Expect(stagehand.Asked.SequenceEqual(new[] { "shortcut lights", "shortcut everything" }), "one press for each tap, got " + string.Join(", ", stagehand.Asked));
                Expect(await PhoneOffersEverythingOff(), "the Quick Settings tile once the switch is on");
            }
            finally
            {
                stagehand.Stop();
            }
            await phone.WaitUntilGoneAsync("the tiles after Stagehand closed", node => node.Text == "Everything off", 15);
            Expect(await PhoneOffersEverythingOff(), "the Quick Settings tile to stay while Stagehand is closed");
            Of<StagehandFeature>().SetEnabled(false);
            for (var deadline = DateTime.UtcNow.AddSeconds(10); await PhoneOffersEverythingOff();)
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
            string[] Viewing() => stagehand.Asked.Where(asked => asked.StartsWith("viewing")).ToArray();
            string[] toldAtStart = null;
            pcScreenHost.Starting = () => toldAtStart = Viewing();
            using (var stream = await OpenPcCapture(1))
            {
                pcScreenHost.Starting = null;
                Expect(toldAtStart.SequenceEqual(new[] { "viewing 30" }), "Stagehand to know about the viewer before the capture wakes the displays, got " + string.Join(", ", toldAtStart));
                await Until("Stagehand to be told again that someone is viewing", () => Viewing().Length == 2, 12);
                fakeSession.Write(PcRequest(1, false));
                await PcState(1);
                await Until("Stagehand to be told that the viewing ended", () => Viewing().Last() == "viewing 0", 5);
            }
            stagehand.KnowsViewing = false;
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
