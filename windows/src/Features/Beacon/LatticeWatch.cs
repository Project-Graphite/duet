using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows.Threading;

namespace Duet
{
    sealed class LatticeWatch
    {
        readonly Action<Action> onUi;
        readonly Action changed;
        readonly DispatcherTimer retry = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        CancellationTokenSource subscription;
        Dictionary<string, object> snapshot;

        public LatticeWatch(Action<Action> onUi, Action changed)
        {
            this.onUi = onUi;
            this.changed = changed;
            retry.Tick += (s, e) => Follow();
        }

        public bool Open => snapshot != null;

        public bool NeedsNewerDuet { get; private set; }

        public bool Takes(string request) => Texts("takes").Contains(request);

        public IEnumerable<string> Texts(string key) =>
            snapshot != null && snapshot.TryGetValue(key, out var list) && list is object[] items ? items.OfType<string>() : Enumerable.Empty<string>();

        public IEnumerable<Dictionary<string, object>> Items(string key) => BeaconFeature.Items(snapshot, key);

        public Dictionary<string, object> Session(string id) => Items("sessions").FirstOrDefault(session => session.Str("id") == id);

        public void Follow()
        {
            if (subscription != null) return;
            var pipe = LatticePipe.Find();
            var newer = pipe?.NeedsNewerDuet == true && pipe.Running;
            if (newer != NeedsNewerDuet)
            {
                NeedsNewerDuet = newer;
                changed();
            }
            retry.IsEnabled = newer || pipe?.Running != true;
            if (retry.IsEnabled) return;
            var mine = subscription = new CancellationTokenSource();
            pipe.Subscribe(state => onUi(() =>
            {
                if (subscription != mine) return;
                snapshot = state;
                changed();
            }), mine.Token).ContinueWith(ended => onUi(() =>
            {
                if (subscription != mine) return;
                if (ended.IsFaulted) Log.Write("lattice: the subscription ended (" + ended.Exception.GetBaseException().GetType().Name + ")");
                Stop();
                retry.Start();
                changed();
            }));
        }

        public void Stop()
        {
            subscription?.Cancel();
            subscription = null;
            snapshot = null;
            NeedsNewerDuet = false;
            retry.Stop();
        }
    }
}
