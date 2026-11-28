using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;

namespace Duet
{
    static class ClipboardText
    {
        const int Attempts = 10;
        const uint DeviceIndependentBitmap = 8;

        static readonly uint PngFormat = RegisterClipboardFormat("PNG");
        const uint UnicodeText = 13;
        const uint Moveable = 2;

        const int ClipboardUpdate = 0x031D;

        static HwndSource owner;

        static HwndSource Owner => owner ?? (owner = new HwndSource(new HwndSourceParameters("Duet clipboard") { ParentWindow = new IntPtr(-3), WindowStyle = 0 }));

        [DllImport("user32.dll", SetLastError = true)]
        static extern bool AddClipboardFormatListener(IntPtr window);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern uint RegisterClipboardFormat(string name);

        [DllImport("user32.dll")]
        static extern bool IsClipboardFormatAvailable(uint format);

        [DllImport("user32.dll")]
        static extern IntPtr GetClipboardData(uint format);

        [DllImport("kernel32.dll")]
        static extern UIntPtr GlobalSize(IntPtr memory);

        static readonly uint Excluded = RegisterClipboardFormat("ExcludeClipboardContentFromMonitorProcessing");
        static readonly uint[] Permissions = { RegisterClipboardFormat("CanIncludeInClipboardHistory"), RegisterClipboardFormat("CanUploadToCloudClipboard") };

        public static void Watch(Action copied)
        {
            Owner.AddHook((IntPtr window, int message, IntPtr wParam, IntPtr lParam, ref bool handled) =>
            {
                if (message == ClipboardUpdate) copied();
                return IntPtr.Zero;
            });
            if (!AddClipboardFormatListener(Owner.Handle)) Log.Write("clipboard watch failed: " + Marshal.GetLastWin32Error());
        }

        static bool Forbidden(uint format)
        {
            var data = GetClipboardData(format);
            if (data == IntPtr.Zero || (ulong)GlobalSize(data) < 4) return false;
            var pointer = GlobalLock(data);
            try
            {
                return Marshal.ReadInt32(pointer) == 0;
            }
            finally
            {
                GlobalUnlock(data);
            }
        }

        static T Shareable<T>(uint[] formats, Func<T> read) where T : class
        {
            for (int attempt = 0; attempt < Attempts; attempt++)
            {
                if (!OpenClipboard(Owner.Handle))
                {
                    Thread.Sleep(50);
                    continue;
                }
                try
                {
                    if (IsClipboardFormatAvailable(Excluded) || Permissions.Any(format => IsClipboardFormatAvailable(format) && Forbidden(format)) || !formats.Any(IsClipboardFormatAvailable)) return null;
                    return read();
                }
                finally
                {
                    CloseClipboard();
                }
            }
            Log.Write("clipboard stayed busy while watching");
            return null;
        }

        static byte[] Bytes(uint format)
        {
            var data = GetClipboardData(format);
            if (data == IntPtr.Zero) return new byte[0];
            var pointer = GlobalLock(data);
            try
            {
                var bytes = new byte[(int)GlobalSize(data)];
                Marshal.Copy(pointer, bytes, 0, bytes.Length);
                return bytes;
            }
            finally
            {
                GlobalUnlock(data);
            }
        }

        public static string TryGetShareable() => Shareable(new[] { UnicodeText }, () =>
        {
            var data = GetClipboardData(UnicodeText);
            if (data == IntPtr.Zero) return null;
            var pointer = GlobalLock(data);
            try
            {
                return Marshal.PtrToStringUni(pointer);
            }
            finally
            {
                GlobalUnlock(data);
            }
        });

        public static BitmapSource TryGetShareableImage() => Shareable(new[] { PngFormat, DeviceIndependentBitmap }, () => ClipboardImage.TryDecode(IsClipboardFormatAvailable(PngFormat) ? Bytes(PngFormat) : ClipboardImage.FromDib(Bytes(DeviceIndependentBitmap))));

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
            for (int attempt = 0; attempt < Attempts; attempt++)
            {
                if (!OpenClipboard(Owner.Handle))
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
                    Log.Write("clipboard busy while reading: " + Log.Describe(error));
                    Thread.Sleep(100);
                }
            }
            return null;
        }
    }
}
