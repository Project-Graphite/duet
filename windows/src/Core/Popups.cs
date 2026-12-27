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
            Tuple.Create(PopupKind.Banners, "Phone notifications", "For the apps set to Banner on the Notifications page."),
            Tuple.Create(PopupKind.Messages, "New messages", "A text message arrives, with a reply box."),
            Tuple.Create(PopupKind.Calls, "Incoming calls", "A card stays up while the phone rings, with Answer on phone, Decline, Silence ringer and Decline with a message, and keeps missed calls until you dismiss them."),
            Tuple.Create(PopupKind.Screenshots, "New screenshots", "A screenshot was taken on the phone."),
            Tuple.Create(PopupKind.Ringing, "PC ringing window", "A window with a Stop button while the phone rings this PC. The sound plays either way."),
            Tuple.Create(PopupKind.Updates, "Updates", "A Duet update is ready to install."),
            Tuple.Create(PopupKind.Connection, "Connection and pairing", "Pairing results, a lost connection or a phone that needs pairing again."),
            Tuple.Create(PopupKind.Phone, "Phone status", "The phone's battery is low, or hands-free extras changed."),
            Tuple.Create(PopupKind.Errors, "Errors and transfers", "Failures, taps the phone is waiting for, and files sent or received.")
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
