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
    abstract class LocalPipe
    {
        const string PipePrefix = @"\\.\pipe\";
        static readonly Encoding Utf8 = new UTF8Encoding(false);

        readonly string name;
        readonly string hello;

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool WaitNamedPipe(string name, int timeout);

        protected LocalPipe(string greeting, string[] endpoint)
        {
            name = endpoint[0].Substring(PipePrefix.Length).Trim();
            hello = greeting + endpoint[1].Trim();
            NeedsNewerDuet = endpoint.Length > 2 && int.TryParse(endpoint[2], out var version) && version > 1;
        }

        public bool NeedsNewerDuet { get; }

        protected static string HomeOf(string variable, string app) => string.IsNullOrEmpty(Environment.GetEnvironmentVariable(variable))
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), app)
            : Environment.GetEnvironmentVariable(variable);

        protected static string[] Endpoint(string home)
        {
            try
            {
                var lines = File.ReadAllLines(Path.Combine(home, "endpoint"));
                return lines.Length < 2 || !lines[0].StartsWith(PipePrefix) || lines[1].Trim().Length != 64 ? null : lines;
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
            {
                return null;
            }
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
                        Log.Write("agents: skipped a snapshot that was too large to read");
                        continue;
                    }
                    if (reply?.Bool("ok") != true || !(reply["snapshot"] is Dictionary<string, object> state)) throw new IOException("the subscription was refused");
                    snapshot(state);
                }
            }
        }

        protected async Task<Dictionary<string, object>> Ask(Dictionary<string, object> request)
        {
            using (var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10)))
            using (var pipe = await Open(timeout.Token))
            using (timeout.Token.Register(pipe.Dispose))
            {
                await Write(pipe, request, timeout.Token);
                var line = await new StreamReader(pipe, Utf8).ReadLineAsync();
                return (line == null ? null : Parse(line)) ?? throw new IOException("the connection closed without a reply");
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
                var greeting = Encoding.ASCII.GetBytes(hello);
                await pipe.WriteAsync(greeting, 0, greeting.Length, cancel);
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
