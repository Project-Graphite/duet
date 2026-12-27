using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Threading;

namespace Duet
{
    sealed class ModAnswer
    {
        public object Value { get; set; }
        public string Error { get; set; }
    }

    sealed class ModsHost
    {
        public const int AwayMilliseconds = 120000;
        public const int ViewBytes = (TlsChannel.MaxLineBytes - 8192) / 6;

        static readonly object Limits = new { view = ViewBytes, views = 2, close = 3000, away = AwayMilliseconds };

        readonly JavaScriptSerializer reader = new JavaScriptSerializer { MaxJsonLength = int.MaxValue, RecursionLimit = Json.Depth };
        readonly Dictionary<long, TaskCompletionSource<ModAnswer>> asked = new Dictionary<long, TaskCompletionSource<ModAnswer>>();
        readonly List<string> early = new List<string>();
        Task opening;
        Graphite.Mods mods;
        bool started;
        bool closed;
        long count;

        public ModsHost(Action<Action> onUi, Dictionary<string, object> app, Action<Dictionary<string, object>> heard)
        {
            app["limits"] = Limits;
            Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
            {
                if (!closed) opening = Task.Run(() => Open(onUi, Json.Write(app), heard));
            }));
        }

        public string Problem { get; private set; }

        public event Action Failed;

        void Open(Action<Action> onUi, string app, Action<Dictionary<string, object>> heard)
        {
            try
            {
                mods = new Graphite.Mods(app, text =>
                {
                    var said = (Dictionary<string, object>)reader.DeserializeObject(text);
                    onUi(() => Hear(said, heard));
                });
                onUi(Start);
            }
            catch (Exception error) when (error is InvalidOperationException || error is DllNotFoundException)
            {
                Log.Write("mods: " + Log.Describe(error));
                onUi(() => Fail(error is DllNotFoundException ? "A file of Duet is missing. Install Duet again to use mods." : error.Message));
            }
        }

        void Start()
        {
            started = true;
            mods.Send("{\"do\":\"start\"}");
            foreach (var request in early) mods.Send(request);
            early.Clear();
        }

        void Fail(string why)
        {
            Problem = why;
            foreach (var waiting in asked.Values) waiting.SetResult(new ModAnswer { Error = why });
            asked.Clear();
            Failed?.Invoke();
        }

        public void Send(string what, params object[] fields) => Send(Json.Named("do", what, fields));

        public void Send(Dictionary<string, object> request)
        {
            if (started) mods.Send(Json.Write(request));
            else if (Problem == null) early.Add(Json.Write(request));
        }

        public Task<ModAnswer> Ask(string what, params object[] fields) => Ask(Json.Named("do", what, fields));

        public Task<ModAnswer> Ask(Dictionary<string, object> request)
        {
            if (Problem != null) return Task.FromResult(new ModAnswer { Error = Problem });
            var waiting = asked[++count] = new TaskCompletionSource<ModAnswer>();
            request["id"] = count;
            Send(request);
            return waiting.Task;
        }

        void Hear(Dictionary<string, object> said, Action<Dictionary<string, object>> heard)
        {
            if (said.Str("e") != "answer")
            {
                heard(said);
                return;
            }
            var id = said.Long("id");
            var waiting = asked[id];
            asked.Remove(id);
            waiting.SetResult(new ModAnswer { Value = said.TryGetValue("value", out var value) ? value : null, Error = said.Str("error") });
        }

        public void Close()
        {
            closed = true;
            opening?.Wait();
            mods?.Dispose();
        }
    }
}
