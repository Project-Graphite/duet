using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Interop;

namespace Duet
{
    static class ClipboardText
    {
        const int Attempts = 10;
        const uint UnicodeText = 13;
        const uint Moveable = 2;

        static HwndSource owner;

        [DllImport("user32.dll", SetLastError = true)]
        static extern bool OpenClipboard(IntPtr window);

        [DllImport("user32.dll")]
        static extern bool EmptyClipboard();

        [DllImport("user32.dll")]
        static extern IntPtr SetClipboardData(uint format, IntPtr data);

        [DllImport("user32.dll")]
        static extern bool CloseClipboard();

        [DllImport("kernel32.dll")]
        static extern IntPtr GlobalAlloc(uint flags, UIntPtr bytes);

        [DllImport("kernel32.dll")]
        static extern IntPtr GlobalLock(IntPtr memory);

        [DllImport("kernel32.dll")]
        static extern bool GlobalUnlock(IntPtr memory);

        [DllImport("kernel32.dll")]
        static extern IntPtr GlobalFree(IntPtr memory);

        public static bool TrySet(string text)
        {
            if (owner == null) owner = new HwndSource(0, 0, 0, 0, 0, "Duet clipboard", IntPtr.Zero);
            for (int attempt = 0; attempt < Attempts; attempt++)
            {
                if (!OpenClipboard(owner.Handle))
                {
                    Thread.Sleep(100);
                    continue;
                }
                try
                {
                    EmptyClipboard();
                    var memory = GlobalAlloc(Moveable, (UIntPtr)((text.Length + 1) * 2));
                    var pointer = GlobalLock(memory);
                    Marshal.Copy(text.ToCharArray(), 0, pointer, text.Length);
                    Marshal.WriteInt16(pointer, text.Length * 2, 0);
                    GlobalUnlock(memory);
                    if (SetClipboardData(UnicodeText, memory) != IntPtr.Zero) return true;
                    GlobalFree(memory);
                    return false;
                }
                finally
                {
                    CloseClipboard();
                }
            }
            Log.Write("clipboard stayed busy while copying");
            return false;
        }

        public static string TryGet()
        {
            for (int attempt = 0; attempt < Attempts; attempt++)
            {
                try
                {
                    return Clipboard.ContainsText() ? Clipboard.GetText() : "";
                }
                catch (COMException error)
                {
                    Log.Write("clipboard busy while reading: " + error.Message);
                    Thread.Sleep(100);
                }
            }
            return null;
        }
    }
}
