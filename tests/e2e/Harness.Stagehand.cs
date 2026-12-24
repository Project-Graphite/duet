using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;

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

        async Task FakeStagehandScenario()
        {
            fakeSession.Write(Json.Message("stagehandLook"));
            await StagehandState(false);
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

        async Task PhoneStagehand()
        {
            await PhoneHome();
            Expect((await phone.ScreenAsync()).All(node => node.Text != "Everything off"), "no Stagehand tiles while it is closed");
            stagehand.Start();
            try
            {
                await phone.WaitForAsync("the Stagehand tiles once it runs", node => node.Text == "Everything off", 15);
                await phone.TapAsync("Lights");
                await phone.WaitForAsync("what Stagehand did", node => node.Text == "The lights are off", 10);
                await SnapshotPhone("stagehand-tiles");
                await phone.TapAsync("Everything off");
                await Until("Everything off to reach Stagehand", () => stagehand.EverythingOff, 10);
                Expect(stagehand.Asked.SequenceEqual(new[] { "shortcut lights", "shortcut everything" }), "one press for each tap, got " + string.Join(", ", stagehand.Asked));
            }
            finally
            {
                stagehand.Stop();
            }
            await phone.WaitUntilGoneAsync("the tiles after Stagehand closed", node => node.Text == "Everything off", 15);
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
