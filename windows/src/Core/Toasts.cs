using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Threading;

namespace Duet
{
    static class Toasts
    {
        const string AppId = "ProjectGraphite.Duet";
        const string Library = "graphite_notifications.dll";
        const int Opened = 0;
        const int Closed = 2;
        const int Moved = 3;
        const int Failed = 4;
        const int Remembered = 50;

        [UnmanagedFunctionPointer(CallingConvention.Winapi, CharSet = CharSet.Unicode)]
        delegate void Listener(int what, string tag, string button, string reply);

        static readonly Listener listener = Hear;
        static readonly List<Toast> shown = new List<Toast>();
        static Dispatcher dispatcher;

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern int SetCurrentProcessExplicitAppUserModelID(string appId);

        [DllImport(Library, ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.U1)]
        static extern bool graphite_notifications_start(byte[] app, Listener heard);

        [DllImport(Library, ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.U1)]
        static extern bool graphite_notifications_show(byte[] card);

        [DllImport(Library, ExactSpelling = true)]
        static extern void graphite_notifications_dismiss(byte[] tag);

        [DllImport(Library, ExactSpelling = true)]
        static extern void graphite_notifications_example();

        [DllImport(Library, ExactSpelling = true)]
        static extern UIntPtr graphite_notifications_settings(byte[] into, UIntPtr room);

        [DllImport(Library, ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.U1)]
        static extern bool graphite_notifications_change(byte[] change);

        static byte[] Utf8(string text) => Encoding.UTF8.GetBytes(text + "\0");

        public static void Identify() => SetCurrentProcessExplicitAppUserModelID(AppId);

        public static void Start(Dispatcher ui)
        {
            dispatcher = ui;
            graphite_notifications_start(Utf8("Duet"), listener);
        }

        public static Dictionary<string, object> Settings()
        {
            var text = new byte[65536];
            var length = (int)graphite_notifications_settings(text, (UIntPtr)text.Length);
            return Json.Read(Encoding.UTF8.GetString(text, 0, length));
        }

        public static void Change(string name, object value)
        {
            if (graphite_notifications_change(Utf8(Json.Write(new Dictionary<string, object> { { name, value } })))) graphite_notifications_example();
            else Log.Write("toast: the settings could not be saved");
            Popups.Refresh();
        }

        public static bool Show(Toast toast)
        {
            shown.RemoveAll(older => older.Tag == toast.Tag);
            if (shown.Count == Remembered) shown.Remove(shown.First(older => !older.Lasts));
            shown.Add(toast);
            var read = graphite_notifications_show(Utf8(Json.Write(new Dictionary<string, object>
            {
                { "tag", toast.Tag },
                { "tone", toast.Tone.ToString().ToLowerInvariant() },
                { "title", toast.Title },
                { "text", toast.Text ?? "" },
                { "image", toast.Image },
                { "opens", toast.Opens },
                { "lasts", toast.Lasts },
                { "urgent", toast.Urgent },
                { "buttons", toast.Buttons.Select(button => new { id = button.Id, label = button.Label, replies = button.SendsInput }) },
                { "choices", toast.Choices }
            })));
            if (!read) Log.Write("toast: a pop-up could not be read");
            return read;
        }

        public static void Dismiss(string tag)
        {
            shown.RemoveAll(toast => toast.Tag == tag);
            graphite_notifications_dismiss(Utf8(tag));
        }

        static void Hear(int what, string tag, string button, string reply) => dispatcher.BeginInvoke(new Action(() => Act(what, tag, button, reply)));

        static void Act(int what, string tag, string button, string reply)
        {
            if (what == Moved) Popups.Refresh();
            if (what == Failed) Log.Write("toast: " + reply);
            var toast = shown.Find(candidate => candidate.Tag == tag);
            if (toast == null) return;
            shown.Remove(toast);
            if (what == Closed) toast.Closed?.Invoke();
            else toast.Activated?.Invoke(what == Opened ? "open" : button, reply.Length == 0 ? null : reply);
        }
    }
}
