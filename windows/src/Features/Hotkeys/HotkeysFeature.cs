using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Input;
using System.Windows.Interop;

namespace Duet
{
    partial class Settings
    {
        public Dictionary<string, string> Hotkeys = new Dictionary<string, string>();
    }

    sealed class Chord
    {
        public const uint Alt = 1;
        public const uint Control = 2;
        public const uint Shift = 4;
        public const uint Windows = 8;

        public readonly uint Modifiers;
        public readonly Key Key;

        public Chord(uint modifiers, Key key)
        {
            Modifiers = modifiers;
            Key = key;
        }

        public int VirtualKey => KeyInterop.VirtualKeyFromKey(Key);

        public bool Valid => (Modifiers & (Alt | Control | Windows)) != 0;

        public bool Same(Chord other) => other != null && other.Modifiers == Modifiers && other.Key == Key;

        public static Chord Pressed(ModifierKeys modifiers, Key key) => new Chord(
            (modifiers.HasFlag(ModifierKeys.Alt) ? Alt : 0) | (modifiers.HasFlag(ModifierKeys.Control) ? Control : 0)
            | (modifiers.HasFlag(ModifierKeys.Shift) ? Shift : 0) | (modifiers.HasFlag(ModifierKeys.Windows) ? Windows : 0), key);

        public static Chord Parse(string text)
        {
            uint modifiers = 0;
            var key = Key.None;
            foreach (var name in text.Split('+').Select(part => part.Trim()))
            {
                if (name == "Ctrl") modifiers |= Control;
                else if (name == "Alt") modifiers |= Alt;
                else if (name == "Shift") modifiers |= Shift;
                else if (name == "Win") modifiers |= Windows;
                else if (!Enum.TryParse(name.Length == 1 && char.IsDigit(name[0]) ? "D" + name : name, true, out key)) return null;
            }
            return key == Key.None ? null : new Chord(modifiers, key);
        }

        public override string ToString()
        {
            var name = Key.ToString();
            return ((Modifiers & Control) != 0 ? "Ctrl+" : "")
                + ((Modifiers & Alt) != 0 ? "Alt+" : "") + ((Modifiers & Shift) != 0 ? "Shift+" : "") + ((Modifiers & Windows) != 0 ? "Win+" : "")
                + (name.Length == 2 && name[0] == 'D' && char.IsDigit(name[1]) ? name.Substring(1) : name);
        }
    }

    sealed class HotkeyBinding
    {
        public readonly string Id;
        public readonly string Label;
        public readonly string Default;
        public readonly Feature Owner;
        public readonly Action Run;

        public HotkeyBinding(string id, string label, string chord, Feature owner, Action run)
        {
            Owner = owner;
            Id = id;
            Label = label;
            Default = chord;
            Run = run;
        }

        public string Problem { get; set; }
    }

    sealed class HotkeysFeature : Feature
    {
        const int HotkeyMessage = 0x0312;
        const uint NoRepeat = 0x4000;
        const int AlreadyRegistered = 1409;

        [DllImport("user32.dll", SetLastError = true)]
        static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint key);

        [DllImport("user32.dll")]
        static extern bool UnregisterHotKey(IntPtr window, int id);

        HwndSource source;
        HotkeyBinding[] registered = new HotkeyBinding[0];

        public HotkeysFeature(PhoneLink link) : base(link)
        {
        }

        public HotkeyBinding[] Bindings { get; private set; } = new HotkeyBinding[0];

        public override System.Windows.FrameworkElement CreateSettingsSection() => new HotkeysSettings(Link, this);

        public void Bind(Feature[] all, Action screenshot, Action toggleRecording)
        {
            HotkeyBinding Quick(string id, string label, string chord)
            {
                var feature = all.First(candidate => candidate.Id == id);
                return new HotkeyBinding(id, label, chord, feature, () => feature.Quick?.Run());
            }
            var screen = all.First(candidate => candidate.Id == "Screen");
            Bindings = new[]
            {
                Quick("Screen", "Show phone screen", "Ctrl+Alt+P"),
                Quick("Audio", "Play phone audio", "Ctrl+Alt+A"),
                Quick("Media", "Play or pause phone media", "Ctrl+Alt+M"),
                Quick("Clipboard", "Send clipboard", "Ctrl+Alt+V"),
                Quick("Ring", "Ring phone", "Ctrl+Alt+F"),
                new HotkeyBinding("Screenshot", "Screenshot of the phone screen", "Ctrl+Alt+S", screen, screenshot),
                new HotkeyBinding("Recording", "Start or stop recording the phone screen", "Ctrl+Alt+R", screen, toggleRecording)
            };
        }

        public Chord ChordOf(HotkeyBinding binding) => Chord.Parse(Link.Settings.Hotkeys.TryGetValue(binding.Id, out var saved) ? saved : binding.Default);

        public bool Customised(HotkeyBinding binding) => Link.Settings.Hotkeys.ContainsKey(binding.Id);

        public void Assign(HotkeyBinding binding, Chord chord)
        {
            Link.Settings.Hotkeys[binding.Id] = chord?.ToString() ?? "";
            Persist();
        }

        public void Reset(HotkeyBinding binding)
        {
            Link.Settings.Hotkeys.Remove(binding.Id);
            Persist();
        }

        void Persist()
        {
            Link.Settings.Save();
            Apply();
        }

        public void Start()
        {
            source = new HwndSource(new HwndSourceParameters("DuetHotkeys") { ParentWindow = new IntPtr(-3) });
            source.AddHook(Hook);
            Apply();
            Link.Changed += () =>
            {
                if (source != null && !Bindings.Where(binding => binding.Owner.Included).SequenceEqual(registered)) Apply();
            };
            var failed = Bindings.Where(binding => binding.Problem != null).ToArray();
            if (failed.Length > 0) ReportError(failed.Length == 1 ? "A shortcut could not be set" : failed.Length + " shortcuts could not be set", string.Join(" ", failed.Select(binding => binding.Problem)) + " Change them in Settings.");
        }

        IntPtr Hook(IntPtr window, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (message != HotkeyMessage) return IntPtr.Zero;
            handled = true;
            Bindings[wParam.ToInt32()].Run();
            return IntPtr.Zero;
        }

        void Apply()
        {
            for (var index = 0; index < Bindings.Length; index++)
            {
                if (source != null) UnregisterHotKey(source.Handle, index);
                Bindings[index].Problem = null;
            }
            registered = Bindings.Where(binding => binding.Owner.Included).ToArray();
            for (var index = 0; index < Bindings.Length && source != null; index++)
            {
                var binding = Bindings[index];
                var chord = ChordOf(binding);
                if (chord == null || !binding.Owner.Included) continue;
                var holder = Bindings.Take(index).FirstOrDefault(other => other.Owner.Included && other.Problem == null && chord.Same(ChordOf(other)));
                if (holder != null) binding.Problem = holder.Label + " in Duet already uses " + chord + ".";
                else if (!RegisterHotKey(source.Handle, index, chord.Modifiers | NoRepeat, (uint)chord.VirtualKey))
                    binding.Problem = Marshal.GetLastWin32Error() == AlreadyRegistered ? chord + " is already used by another app or by Windows." : "Windows refused " + chord + ": " + new Win32Exception().Message;
            }
            Notify();
        }

        public override void Shutdown()
        {
            if (source == null) return;
            for (var index = 0; index < Bindings.Length; index++) UnregisterHotKey(source.Handle, index);
            source.Dispose();
            source = null;
        }
    }
}
