using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Duet
{
    sealed class PhoneRequests
    {
        readonly PhoneLink link;
        readonly Dictionary<int, TaskCompletionSource<Dictionary<string, object>>> pending = new Dictionary<int, TaskCompletionSource<Dictionary<string, object>>>();
        int next;

        public PhoneRequests(PhoneLink link, params string[] replies)
        {
            this.link = link;
            foreach (var reply in replies) link.On(reply, Resolve);
            link.SessionClosed += () =>
            {
                foreach (var waiting in pending.Values) waiting.TrySetResult(null);
                pending.Clear();
            };
        }

        public Task<Dictionary<string, object>> Ask(Dictionary<string, object> message, int timeoutMs = 15000)
        {
            var waiting = new TaskCompletionSource<Dictionary<string, object>>();
            if (!link.IsConnected)
            {
                waiting.SetResult(null);
                return waiting.Task;
            }
            var id = ++next;
            message["request"] = id;
            if (!link.Send(message))
            {
                waiting.SetResult(Json.Message("refused", "ok", false, "error", "too-large"));
                return waiting.Task;
            }
            pending[id] = waiting;
            Task.Delay(timeoutMs).ContinueWith(_ => link.OnUi(() =>
            {
                if (pending.Remove(id)) waiting.TrySetResult(null);
            }));
            return waiting.Task;
        }

        void Resolve(Dictionary<string, object> reply)
        {
            if (!(reply.TryGetValue("request", out var request) && request is int id) || !pending.TryGetValue(id, out var waiting)) return;
            pending.Remove(id);
            waiting.TrySetResult(reply);
        }
    }
}
