using System;
using System.Collections.Generic;
using System.Linq;

namespace Duet
{
    partial class Settings
    {
        public bool FeaturesOnly;
        public List<string> FeaturesSelected = new List<string>();
        public long FeaturesChanged;
    }

    sealed class FeatureChoice
    {
        public readonly string Id;
        public readonly string Title;
        public readonly Feature[] Features;
        public readonly PopupKind[] Popups;

        public FeatureChoice(string id, string title, Feature[] features, params PopupKind[] popups)
        {
            Id = id;
            Title = title;
            Features = features;
            Popups = popups;
        }
    }

    sealed class FeatureHandlers
    {
        readonly List<KeyValuePair<Feature, Action>> handlers = new List<KeyValuePair<Feature, Action>>();

        public void Add(Feature owner, Action handler) => handlers.Add(new KeyValuePair<Feature, Action>(owner, handler));

        public void Remove(Action handler) => handlers.RemoveAll(entry => entry.Value == handler);

        public void Run(Func<Feature, bool> wanted)
        {
            foreach (var entry in handlers.ToArray())
                if (wanted(entry.Key)) entry.Value();
        }
    }

    sealed partial class PhoneLink
    {
        readonly FeatureHandlers connected = new FeatureHandlers();
        readonly FeatureHandlers sessionEnding = new FeatureHandlers();
        readonly FeatureHandlers sessionClosed = new FeatureHandlers();
        Feature composing;
        Action displaysChanged;
        Action pasteRequested;
        Action<string[]> filesDropped;
        Action<bool, bool> desktopStateChanged;

        public FeatureChoice[] Choices { get; private set; } = new FeatureChoice[0];
        public bool OnlySelected => Settings.FeaturesOnly;

        public event Action Connected
        {
            add => connected.Add(composing, value);
            remove => connected.Remove(value);
        }

        public event Action SessionEnding
        {
            add => sessionEnding.Add(composing, value);
            remove => sessionEnding.Remove(value);
        }

        public event Action SessionClosed
        {
            add => sessionClosed.Add(composing, value);
            remove => sessionClosed.Remove(value);
        }

        public event Action DisplaysChanged
        {
            add => displaysChanged += Owned(value);
            remove => displaysChanged -= value;
        }

        public event Action PasteRequested
        {
            add => pasteRequested += Owned(value);
            remove => pasteRequested -= value;
        }

        public event Action<string[]> FilesDropped
        {
            add
            {
                var owner = composing;
                filesDropped += owner == null ? value : paths =>
                {
                    if (Includes(owner)) value(paths);
                };
            }
            remove => filesDropped -= value;
        }

        public event Action<bool, bool> DesktopStateChanged
        {
            add
            {
                var owner = composing;
                desktopStateChanged += owner == null ? value : (locked, sleeping) =>
                {
                    if (Includes(owner)) value(locked, sleeping);
                };
            }
            remove => desktopStateChanged -= value;
        }

        Action Owned(Action handler)
        {
            var owner = composing;
            return owner == null ? handler : () =>
            {
                if (Includes(owner)) handler();
            };
        }

        public void Add(Feature feature)
        {
            features.Add(feature);
            composing = feature;
        }

        public void On(string type, Action<Dictionary<string, object>> handler)
        {
            var owner = composing;
            handlers.Add(type, owner == null ? handler : message =>
            {
                if (Includes(owner)) handler(message);
            });
        }

        public void Offer(FeatureChoice[] choices)
        {
            composing = null;
            Choices = choices;
            foreach (var feature in features.Where(feature => !Includes(feature))) feature.Shutdown();
        }

        public bool Includes(FeatureChoice choice) => !Settings.FeaturesOnly || Settings.FeaturesSelected.Contains(choice.Id);

        public bool Chooses(Feature feature) => Choices.Any(choice => choice.Features.Contains(feature));

        public bool Includes(Feature feature) => Choices.Where(choice => choice.Features.Contains(feature)).All(Includes);

        public bool Shows(PopupKind kind) => Choices.Where(choice => choice.Popups.Contains(kind)).All(Includes);

        public void LimitFeatures(bool only) => ChooseFeatures(only,
            only && !Choices.Any(choice => Settings.FeaturesSelected.Contains(choice.Id)) ? Choices.Select(choice => choice.Id) : Settings.FeaturesSelected);

        public void SelectFeature(string id, bool selected) =>
            ChooseFeatures(Settings.FeaturesOnly, selected ? Settings.FeaturesSelected.Concat(new[] { id }) : Settings.FeaturesSelected.Where(chosen => chosen != id));

        void ChooseFeatures(bool only, IEnumerable<string> selected)
        {
            ApplyFeatures(only, selected, Math.Max(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), Settings.FeaturesChanged + 1));
            SendFeatures();
        }

        void SendFeatures() => Send(Json.Message("features", "only", Settings.FeaturesOnly, "selected", Settings.FeaturesSelected.ToArray(), "changed", Settings.FeaturesChanged));

        void ReceiveFeatures(Dictionary<string, object> message)
        {
            if (message.TryGetValue("only", out var only) && only is bool limited && message.TryGetValue("selected", out var sent) && sent is object[] selected &&
                message.Number("changed", Settings.FeaturesChanged + 1, long.MaxValue) is long changed)
                ApplyFeatures(limited, selected.OfType<string>(), changed);
        }

        void ApplyFeatures(bool only, IEnumerable<string> selected, long changed)
        {
            var before = features.Where(Includes).ToList();
            Settings.FeaturesOnly = only;
            Settings.FeaturesSelected = selected.Distinct().ToList();
            Settings.FeaturesChanged = changed;
            Settings.Save();
            var left = before.Where(feature => !Includes(feature)).ToList();
            sessionEnding.Run(left.Contains);
            sessionClosed.Run(left.Contains);
            foreach (var feature in left)
            {
                feature.Shutdown();
                feature.ClearResult();
            }
            var joined = features.Where(feature => Includes(feature) && !before.Contains(feature)).ToList();
            foreach (var feature in joined) feature.Resume();
            if (IsConnected) connected.Run(joined.Contains);
            Notify();
        }
    }
}
