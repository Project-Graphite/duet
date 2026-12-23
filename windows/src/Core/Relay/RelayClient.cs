using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace Duet
{
    enum RelayState { Connecting, Ready, Unreachable, Removed }

    sealed class RelayClient : IDisposable
    {
        const int ReplacedByNewerLine = 4001;
        const int AnswerMilliseconds = 10000;
        static readonly int[] RetrySeconds = { 1, 2, 5, 15, 30, 60 };

        readonly string host;
        readonly RelayKey key;
        readonly Action<RelaySocket> called;
        readonly Action<RelayState, Dictionary<string, object>> changed;
        readonly CancellationTokenSource stopped = new CancellationTokenSource();
        readonly ConcurrentDictionary<int, TaskCompletionSource<Dictionary<string, object>>> asked = new ConcurrentDictionary<int, TaskCompletionSource<Dictionary<string, object>>>();
        CancellationTokenSource turn = new CancellationTokenSource();
        volatile RelaySocket line;
        int lastRequest;

        public RelayClient(string host, RelayKey key, Action<RelaySocket> called, Action<RelayState, Dictionary<string, object>> changed)
        {
            this.host = host;
            this.key = key;
            this.called = called;
            this.changed = changed;
            _ = Run();
        }

        public void Refresh() => Interlocked.Exchange(ref turn, new CancellationTokenSource()).Cancel();

        async Task Run()
        {
            using (key) await Listen().ConfigureAwait(false);
        }

        async Task Listen()
        {
            var failures = 0;
            while (!stopped.IsCancellationRequested)
            {
                var turn = Volatile.Read(ref this.turn);
                using (var stop = CancellationTokenSource.CreateLinkedTokenSource(stopped.Token, turn.Token))
                {
                    var replaced = false;
                    try
                    {
                        using (var opened = await RelaySocket.Open(host, stop.Token).ConfigureAwait(false))
                        {
                            var ready = await opened.Ask(Json.Message("listen", "device", key.Device, "proof", key.Prove(host, opened.Nonce, "listen", "")), stop.Token).ConfigureAwait(false);
                            line = opened;
                            failures = 0;
                            changed(RelayState.Ready, ready);
                            while (await opened.Hear(stop.Token).ConfigureAwait(false) is Dictionary<string, object> message)
                            {
                                if (message.Str("t") == "call") _ = Answer(message.Str("ticket"));
                                else if (message.Str("t") == "reply" && message.Int("id") is int id && asked.TryGetValue(id, out var reply)) reply.TrySetResult(message);
                            }
                            replaced = opened.CloseCode == ReplacedByNewerLine;
                        }
                    }
                    catch (RelayRefused refused) when (refused.Reason == "unknown-device")
                    {
                        changed(RelayState.Removed, null);
                        return;
                    }
                    catch (IOException error)
                    {
                        if (!stop.IsCancellationRequested) Log.Write("relay: " + Log.Describe(error));
                    }
                    finally
                    {
                        line = null;
                    }
                    if (stop.IsCancellationRequested) continue;
                    changed(failures == 0 ? RelayState.Connecting : RelayState.Unreachable, null);
                    try
                    {
                        await Task.Delay(TimeSpan.FromSeconds(RetrySeconds[replaced ? RetrySeconds.Length - 1 : Math.Min(failures++, RetrySeconds.Length - 1)]), stop.Token).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException)
                    {
                        failures = 0;
                    }
                }
            }
        }

        async Task Answer(string ticket)
        {
            RelaySocket opened = null;
            try
            {
                opened = await RelaySocket.Open(host, stopped.Token).ConfigureAwait(false);
                await opened.Ask(Json.Message("answer", "ticket", ticket), stopped.Token).ConfigureAwait(false);
            }
            catch (IOException error)
            {
                Log.Write("relay call: " + Log.Describe(error));
                opened?.Dispose();
                return;
            }
            called(opened);
        }

        public async Task<Dictionary<string, object>> Ask(string type, params object[] fields)
        {
            var id = Interlocked.Increment(ref lastRequest);
            var reply = asked[id] = new TaskCompletionSource<Dictionary<string, object>>(TaskCreationOptions.RunContinuationsAsynchronously);
            try
            {
                var request = Json.Message(type, fields);
                request["id"] = id;
                await (line ?? throw new IOException("The relay is not connected")).Say(request, stopped.Token).ConfigureAwait(false);
                if (await Task.WhenAny(reply.Task, Task.Delay(AnswerMilliseconds, stopped.Token)).ConfigureAwait(false) != reply.Task) throw new IOException("The relay did not answer in time");
                var answer = await reply.Task.ConfigureAwait(false);
                return answer.Str("error") is string error ? throw new RelayRefused(error) : answer;
            }
            finally
            {
                asked.TryRemove(id, out _);
            }
        }

        public void Dispose() => stopped.Cancel();
    }
}
