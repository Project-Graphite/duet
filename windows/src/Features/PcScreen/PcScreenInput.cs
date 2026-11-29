using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace Duet
{
    interface IPcScreenInputSink
    {
        string Check(PcScreenMonitor monitor);
        void Pointer(double x, double y, int button, bool? down, int dx, int dy);
        void Key(ushort key, ushort[] modifiers);
        void Text(string text);
        void Release();
    }

    sealed class PcScreenInput
    {
        static readonly Dictionary<string, ushort> Modifiers = new Dictionary<string, ushort>
        {
            ["ctrl"] = 0xA2, ["alt"] = 0xA4, ["shift"] = 0xA0, ["win"] = 0x5B
        };
        static readonly Dictionary<string, ushort> Keys = new Dictionary<string, ushort>(Modifiers)
        {
            ["escape"] = 0x1B, ["tab"] = 9, ["enter"] = 13, ["backspace"] = 8, ["space"] = 32,
            ["left"] = 0x25, ["up"] = 0x26, ["right"] = 0x27, ["down"] = 0x28, ["delete"] = 0x2E,
            ["insert"] = 0x2D, ["home"] = 0x24, ["end"] = 0x23, ["pageup"] = 0x21, ["pagedown"] = 0x22
        };
        static PcScreenInput()
        {
            for (var key = 'a'; key <= 'z'; key++) Keys[key.ToString()] = char.ToUpperInvariant(key);
            for (var key = '0'; key <= '9'; key++) Keys[key.ToString()] = key;
            for (var i = 1; i <= 12; i++) Keys["f" + i] = (ushort)(0x6F + i);
        }

        readonly IPcScreenInputSink sink;
        long lastMove;

        public PcScreenInput(IPcScreenInputSink sink) { this.sink = sink; }

        public string Check(PcScreenMonitor monitor) => sink.Check(monitor);

        public void Release() => sink.Release();

        public string Handle(Dictionary<string, object> message)
        {
            switch (message.Str("t"))
            {
                case "pointer":
                    var action = message.Str("action");
                    if (action == "cancel")
                    {
                        sink.Release();
                        return null;
                    }
                    if (!Position(message, out var x, out var y)) return null;
                    var name = message.Str("button");
                    var button = name == "left" ? 1 : name == "right" ? 2 : 0;
                    if ((action == "down" || action == "up") && button != 0)
                        sink.Pointer(x, y, button, action == "down", 0, 0);
                    if (action == "move" && Stopwatch.GetTimestamp() - lastMove >= Stopwatch.Frequency / 120)
                    {
                        lastMove = Stopwatch.GetTimestamp();
                        sink.Pointer(x, y, 0, null, 0, 0);
                    }
                    break;
                case "scroll":
                    if (Position(message, out var sx, out var sy) && Delta(message, "dx", out var dx) && Delta(message, "dy", out var dy) && (dx != 0 || dy != 0))
                        sink.Pointer(sx, sy, 0, null, dx, dy);
                    break;
                case "key":
                    var keyName = message.Str("key");
                    if (keyName == null || !Keys.TryGetValue(keyName, out var key)) return null;
                    var modifiers = new List<ushort>();
                    if (message.TryGetValue("modifiers", out var raw))
                    {
                        if (!(raw is IList list) || list.Count > Modifiers.Count) return null;
                        foreach (var item in list)
                        {
                            if (!(item is string modifier) || !Modifiers.TryGetValue(modifier, out var code) ||
                                modifiers.Contains(code) || code == key) return null;
                            modifiers.Add(code);
                        }
                    }
                    sink.Key(key, modifiers.ToArray());
                    break;
                case "text":
                    if (message.TryGetValue("value", out var value) && value is string text && text.Length > 0 &&
                        text.Length <= 256 && !text.Any(char.IsControl))
                        sink.Text(text);
                    break;
            }
            return null;
        }

        static bool Position(Dictionary<string, object> message, out double x, out double y)
        {
            var validX = Number(message, "x", out x) && x >= 0 && x <= 1;
            return Number(message, "y", out y) && y >= 0 && y <= 1 && validX;
        }

        static bool Delta(Dictionary<string, object> message, string field, out int value)
        {
            value = 0;
            if (!Number(message, field, out var number) || number != Math.Truncate(number)) return false;
            value = (int)Math.Max(-10, Math.Min(10, number));
            return true;
        }

        static bool Number(Dictionary<string, object> message, string field, out double number)
        {
            number = 0;
            if (!message.TryGetValue(field, out var value) || !(value is int || value is long || value is decimal || value is double)) return false;
            number = Convert.ToDouble(value);
            return !double.IsNaN(number) && !double.IsInfinity(number);
        }
    }

    sealed class WindowsPcScreenInput : IPcScreenInputSink
    {
        [StructLayout(LayoutKind.Sequential)]
        internal struct Input
        {
            public uint Type;
            public InputData Data;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal struct MouseInput
        {
            public int X, Y, Data;
            public uint Flags, Time;
            public IntPtr Extra;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal struct KeyInput
        {
            public ushort Key, Scan;
            public uint Flags, Time;
            public IntPtr Extra;
        }

        [StructLayout(LayoutKind.Explicit)]
        internal struct InputData
        {
            [FieldOffset(0)] public MouseInput Mouse;
            [FieldOffset(0)] public KeyInput Key;
        }

        [DllImport("user32.dll")]
        static extern IntPtr OpenInputDesktop(uint flags, bool inherit, uint access);

        [DllImport("user32.dll")]
        static extern bool CloseDesktop(IntPtr desktop);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern bool GetUserObjectInformation(IntPtr desktop, int index, StringBuilder name, int length, out int needed);

        [DllImport("user32.dll")]
        static extern int GetSystemMetrics(int index);

        [DllImport("user32.dll")]
        static extern uint SendInput(uint count, Input[] events, int size);

        readonly HashSet<int> buttons = new HashSet<int>();
        readonly List<Input> heldKeys = new List<Input>();
        readonly Func<Input[], uint> send;
        readonly Func<bool> interactive;
        internal PcScreenMonitor monitor;
        bool unreleased;

        public WindowsPcScreenInput() : this(events => SendInput((uint)events.Length, events, Marshal.SizeOf(typeof(Input))), Interactive) { }

        internal WindowsPcScreenInput(Func<Input[], uint> send, Func<bool> interactive)
        {
            this.send = send;
            this.interactive = interactive;
        }

        public static bool Interactive()
        {
            var desktop = OpenInputDesktop(0, false, 1);
            if (desktop == IntPtr.Zero) return false;
            try
            {
                var name = new StringBuilder(64);
                return GetUserObjectInformation(desktop, 2, name, name.Capacity * sizeof(char), out _) &&
                    string.Equals(name.ToString(), "Default", StringComparison.OrdinalIgnoreCase);
            }
            finally { CloseDesktop(desktop); }
        }

        public string Check(PcScreenMonitor selected)
        {
            var status = NativeMedia.DuetDesktopStatus(ref selected.Native);
            if (status != 0) return status == 2 ? "secure-desktop" : "monitor-lost";
            monitor = selected;
            return null;
        }

        static int Absolute(double fraction, int start, int length, int origin, int desktopLength) =>
            (int)Math.Min(65535, Math.Max(0, Math.Ceiling((start + Math.Round(fraction * (length - 1)) - origin) * 65536 / desktopLength)));

        public void Pointer(double x, double y, int button, bool? down, int dx, int dy)
        {
            if (!Ready()) return;
            var width = GetSystemMetrics(78);
            var height = GetSystemMetrics(79);
            if (width <= 0 || height <= 0) return;
            var move = Mouse(0xC001);
            move.Data.Mouse.X = Absolute(x, monitor.Native.Left, monitor.Width, GetSystemMetrics(76), width);
            move.Data.Mouse.Y = Absolute(y, monitor.Native.Top, monitor.Height, GetSystemMetrics(77), height);
            var events = new List<Input> { move };
            var transition = down.HasValue && buttons.Contains(button) != down.Value;
            if (transition) events.Add(Mouse(ButtonFlags(button, down.Value)));
            if (dx != 0) events.Add(Mouse(0x1000, dx * 120));
            if (dy != 0) events.Add(Mouse(0x0800, -dy * 120));
            var sent = send(events.ToArray());
            if (transition && sent >= 2)
            {
                if (down.Value) buttons.Add(button);
                else buttons.Remove(button);
            }
        }

        static uint ButtonFlags(int button, bool down) => button == 1 ? (down ? 2u : 4u) : (down ? 8u : 16u);

        static Input Mouse(uint flags, int data = 0) => new Input { Data = new InputData { Mouse = new MouseInput { Flags = flags, Data = data } } };

        static Input Keyboard(ushort key, ushort scan, uint flags) =>
            new Input { Type = 1, Data = new InputData { Key = new KeyInput { Key = key, Scan = scan, Flags = flags } } };

        public void Key(ushort key, ushort[] modifiers) => SendKeys(modifiers.Concat(new[] { key })
            .Select(code => Keyboard(code, 0, code == 0x5B || (code >= 0x21 && code <= 0x28) || code == 0x2D || code == 0x2E ? 1u : 0u)).ToArray(), true);

        public void Text(string text) => SendKeys(text.Select(character => Keyboard(0, character, 4)).ToArray(), false);

        static Input Up(Input input)
        {
            input.Data.Key.Flags |= 2;
            return input;
        }

        void SendKeys(Input[] keys, bool chord)
        {
            if (!Ready()) return;
            var events = chord ? keys.Concat(keys.Reverse().Select(Up)).ToArray()
                : keys.SelectMany(key => new[] { key, Up(key) }).ToArray();
            var sent = (int)send(events);
            for (var i = 0; i < sent; i++)
            {
                if ((events[i].Data.Key.Flags & 2) != 0) heldKeys.RemoveAt(heldKeys.Count - 1);
                else heldKeys.Add(Up(events[i]));
            }
            if (sent >= events.Length) return;
            TryRelease();
        }

        bool Ready() => !unreleased || TryRelease();

        public void Release() => TryRelease();

        bool TryRelease()
        {
            var pressed = buttons.ToArray();
            var events = heldKeys.AsEnumerable().Reverse().Concat(pressed.Select(button => Mouse(ButtonFlags(button, false)))).ToArray();
            unreleased = events.Length > 0;
            if (!unreleased || !interactive()) return !unreleased;
            var sent = (int)send(events);
            var keysSent = Math.Min(sent, heldKeys.Count);
            heldKeys.RemoveRange(heldKeys.Count - keysSent, keysSent);
            foreach (var button in pressed.Take(Math.Max(0, sent - keysSent))) buttons.Remove(button);
            unreleased = heldKeys.Count + buttons.Count > 0;
            return !unreleased;
        }
    }
}
