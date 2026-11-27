using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace Duet
{
    sealed class BeaconPipe
    {
        const string PipePrefix = @"\\.\pipe\";
        static readonly Encoding Utf8 = new UTF8Encoding(false);

        readonly string name;
        readonly string token;

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool WaitNamedPipe(string name, int timeout);

        BeaconPipe(string name, string token)
        {
            this.name = name;
            this.token = token;
        }

        public static string Home => string.IsNullOrEmpty(Environment.GetEnvironmentVariable("BEACON_HOME"))
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Beacon")
            : Environment.GetEnvironmentVariable("BEACON_HOME");

        public static BeaconPipe Find()
        {
            string[] lines;
            try
            {
                lines = File.ReadAllLines(Path.Combine(Home, "endpoint"));
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
            {
                return null;
            }
            if (lines.Length < 2 || !lines[0].StartsWith(PipePrefix) || lines[1].Trim().Length != 64) return null;
            return new BeaconPipe(lines[0].Substring(PipePrefix.Length).Trim(), lines[1].Trim());
        }

        public bool Running => WaitNamedPipe(PipePrefix + name, 1) || Marshal.GetLastWin32Error() != 2;

        public async Task Subscribe(Action<Dictionary<string, object>> snapshot, CancellationToken cancel)
        {
            using (var pipe = await Open(cancel))
            using (cancel.Register(pipe.Dispose))
            {
                await Write(pipe, new Dictionary<string, object> { ["op"] = "subscribe" }, cancel);
                var reader = new StreamReader(pipe, Utf8);
                string line;
                while ((line = await reader.ReadLineAsync()) != null)
                {
                    Dictionary<string, object> reply;
                    try
                    {
                        reply = Parse(line);
                    }
                    catch (ArgumentException)
                    {
                        Log.Write("beacon: skipped a snapshot that was too large to read");
                        continue;
                    }
                    if (reply?.Bool("ok") != true || !(reply["snapshot"] is Dictionary<string, object> state)) throw new IOException("beacon refused the subscription");
                    snapshot(state);
                }
            }
        }

        public Task<Dictionary<string, object>> Decide(long id, Dictionary<string, object> decision) =>
            Ask(new Dictionary<string, object> { ["op"] = "decide", ["id"] = id, ["decision"] = decision });

        public Task<Dictionary<string, object>> QueuePrompt(string sessionId, string text) =>
            Ask(new Dictionary<string, object> { ["op"] = "queue_prompt", ["session_id"] = sessionId, ["text"] = text });

        public Task<Dictionary<string, object>> Acknowledge(string sessionId) =>
            Ask(new Dictionary<string, object> { ["op"] = "acknowledge", ["session_id"] = sessionId });

        public Task<Dictionary<string, object>> Detail(string sessionId) =>
            Ask(new Dictionary<string, object> { ["op"] = "detail", ["session_id"] = sessionId });

        async Task<Dictionary<string, object>> Ask(Dictionary<string, object> request)
        {
            using (var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10)))
            using (var pipe = await Open(timeout.Token))
            using (timeout.Token.Register(pipe.Dispose))
            {
                await Write(pipe, request, timeout.Token);
                var line = await new StreamReader(pipe, Utf8).ReadLineAsync();
                return (line == null ? null : Parse(line)) ?? throw new IOException("beacon closed the connection without a reply");
            }
        }

        static Dictionary<string, object> Parse(string line) =>
            new JavaScriptSerializer { MaxJsonLength = 16 * 1024 * 1024 }.DeserializeObject(line) as Dictionary<string, object>;

        async Task<NamedPipeClientStream> Open(CancellationToken cancel)
        {
            var pipe = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous);
            try
            {
                await pipe.ConnectAsync(2000, cancel);
                var hello = Encoding.ASCII.GetBytes("BCC1" + token);
                await pipe.WriteAsync(hello, 0, hello.Length, cancel);
                return pipe;
            }
            catch
            {
                pipe.Dispose();
                throw;
            }
        }

        static async Task Write(Stream pipe, Dictionary<string, object> request, CancellationToken cancel)
        {
            var line = Utf8.GetBytes(Json.Write(request) + "\n");
            await pipe.WriteAsync(line, 0, line.Length, cancel);
            await pipe.FlushAsync(cancel);
        }
    }
}
