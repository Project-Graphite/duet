using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Duet.E2E
{
    sealed class BeaconServer : PipeServer
    {
        public BeaconServer(string home) : base(home, "BCC1") { }

        protected override string Reply(Dictionary<string, object> request) => request.Str("op") == "queue_prompt" ? "{\"ok\":true,\"prompt_path\":\"at_turn_end\"}"
            : request.Str("op") == "detail" ? "{\"ok\":true,\"detail\":{\"session_id\":\"s1\",\"timeline\":[],\"last_message\":\"Done\",\"steps\":[{\"id\":\"1\",\"t_ms\":1,\"kind\":\"tool\",\"label\":\"Run tests\",\"status\":\"ok\",\"duration_ms\":1200}],\"tasks\":[{\"id\":\"1\",\"subject\":\"Review the queue\",\"done\":true},{\"id\":\"2\",\"subject\":\"Check the build\",\"done\":false},{\"id\":\"3\",\"subject\":\"Write the summary\",\"done\":false}]}}"
            : "{\"ok\":true}";
    }

    sealed class LatticeServer : PipeServer
    {
        public LatticeServer(string home) : base(home, "LAT1") { }

        protected override string Reply(Dictionary<string, object> request) => request.Str("text") == "refuse this" ? "{\"ok\":false,\"error\":\"That session is not open any more\"}"
            : request.Str("op") == "say" ? "{\"ok\":true,\"at_turn_end\":true}" : "{\"ok\":true}";
    }

    abstract class PipeServer : IDisposable
    {
        static readonly Encoding Utf8 = new UTF8Encoding(false);

        readonly string greeting;
        readonly string name = "agents-e2e" + Guid.NewGuid().ToString("N").Substring(0, 16);
        readonly CancellationTokenSource stop = new CancellationTokenSource();
        volatile string snapshot;
        int subscribers;

        protected PipeServer(string home, string greeting)
        {
            this.greeting = greeting;
            Directory.CreateDirectory(home);
            File.WriteAllLines(Path.Combine(home, "endpoint"), new[] { @"\\.\pipe\" + name, Token });
            Task.Run(Serve);
        }

        public string Token { get; } = Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N");

        public ConcurrentQueue<Dictionary<string, object>> Requests { get; } = new ConcurrentQueue<Dictionary<string, object>>();

        public int Subscribers => Volatile.Read(ref subscribers);

        public void Publish(Dictionary<string, object> state) => snapshot = Json.Write(new Dictionary<string, object> { ["ok"] = true, ["snapshot"] = state });

        async Task Serve()
        {
            while (!stop.IsCancellationRequested)
            {
                var pipe = new NamedPipeServerStream(name, PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
                try
                {
                    await pipe.WaitForConnectionAsync(stop.Token);
                }
                catch (OperationCanceledException)
                {
                    pipe.Dispose();
                    return;
                }
                _ = Task.Run(() => Handle(pipe));
            }
        }

        async Task Handle(NamedPipeServerStream pipe)
        {
            using (pipe)
            {
                try
                {
                    var hello = new byte[68];
                    for (var read = 0; read < hello.Length;)
                    {
                        var count = await pipe.ReadAsync(hello, read, hello.Length - read);
                        if (count == 0) return;
                        read += count;
                    }
                    if (Encoding.ASCII.GetString(hello) != greeting + Token) return;
                    var reader = new StreamReader(pipe, Utf8);
                    var writer = new StreamWriter(pipe, Utf8) { AutoFlush = true, NewLine = "\n" };
                    var line = await reader.ReadLineAsync();
                    if (line == null) return;
                    var request = Json.Read(line);
                    if (request.Str("op") == "subscribe")
                    {
                        await Stream(reader, writer);
                        return;
                    }
                    Requests.Enqueue(request);
                    await writer.WriteLineAsync(Reply(request));
                }
                catch (Exception error) when (error is IOException || error is ObjectDisposedException)
                {
                    return;
                }
            }
        }

        async Task Stream(StreamReader reader, StreamWriter writer)
        {
            Interlocked.Increment(ref subscribers);
            try
            {
                var closed = reader.ReadLineAsync();
                string sent = null;
                while (!closed.IsCompleted && !stop.IsCancellationRequested)
                {
                    var current = snapshot;
                    if (current != null && current != sent)
                    {
                        await writer.WriteLineAsync(current);
                        sent = current;
                    }
                    await Task.WhenAny(closed, Task.Delay(100));
                }
            }
            finally
            {
                Interlocked.Decrement(ref subscribers);
            }
        }

        protected abstract string Reply(Dictionary<string, object> request);

        public void Dispose() => stop.Cancel();
    }
}
