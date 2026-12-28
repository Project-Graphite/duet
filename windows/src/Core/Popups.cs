using System;
using System.Collections.Generic;
using System.Linq;

namespace Duet
{
    enum PopupKind { Banners, Messages, Calls, Screenshots, Ringing, Updates, Connection, Phone, Errors }

    enum PopupLevel { Off, Important, All, Chosen }

    partial class Settings
    {
        public Dictionary<string, bool> Popups = new Dictionary<string, bool>();
    }

    static class Popups
    {
        public static readonly Tuple<PopupKind, string, string>[] Kinds =
        {
            Tuple.Create(PopupKind.Banners, "Phone notifications", "Shows alerts from apps set to Banner in Notifications."),
            Tuple.Create(PopupKind.Messages, "New messages", "Reply to texts from the pop-up."),
            Tuple.Create(PopupKind.Calls, "Incoming calls", "Answer on your phone, decline, silence the ringer or decline with a message. Missed calls stay visible until dismissed."),
            Tuple.Create(PopupKind.Screenshots, "New screenshots", "Shows new screenshots from your phone."),
            Tuple.Create(PopupKind.Ringing, "PC ringing window", "Shows a Stop button when your phone rings this PC. The PC rings even with this window off."),
            Tuple.Create(PopupKind.Updates, "Updates", "A Duet update is ready to install."),
            Tuple.Create(PopupKind.Connection, "Connection and pairing", "Pairing results, lost connections and requests to pair again."),
            Tuple.Create(PopupKind.Phone, "Phone status", "Low battery alerts and changes to Hands-free extras."),
            Tuple.Create(PopupKind.Errors, "Errors and transfers", "Errors, actions needed on your phone and file transfers.")
        };

        public static event Action Changed;

        public static bool Allows(Settings settings, PopupKind kind) => settings.Popups.TryGetValue(kind.ToString(), out var on) && on;

        public static bool Allows(Settings settings, Toast toast) => toast.Always || Allows(settings, toast.Kind);

        static readonly PopupKind[] Important = { PopupKind.Messages, PopupKind.Calls, PopupKind.Ringing };

        public static PopupLevel Level(Settings settings)
        {
            var on = Kinds.Select(kind => kind.Item1).Where(kind => Allows(settings, kind)).ToList();
            return on.Count == 0 ? PopupLevel.Off : on.Count == Kinds.Length ? PopupLevel.All : on.SequenceEqual(Important) ? PopupLevel.Important : PopupLevel.Chosen;
        }

        public static void Use(Settings settings, PopupLevel level)
        {
            foreach (var kind in Kinds) settings.Popups[kind.Item1.ToString()] = level == PopupLevel.All || level == PopupLevel.Important && Important.Contains(kind.Item1);
            settings.Save();
            Changed?.Invoke();
        }

        public static void Set(Settings settings, PopupKind kind, bool on)
        {
            settings.Popups[kind.ToString()] = on;
            settings.Save();
            Changed?.Invoke();
        }

        public static void Refresh() => Changed?.Invoke();
    }
}
