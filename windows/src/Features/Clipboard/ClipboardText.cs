using System;
using System.IO;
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
        const uint Bitmap = 2;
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

        static readonly string[] PrivacyFormats = { "ExcludeClipboardContentFromMonitorProcessing", "CanIncludeInClipboardHistory", "CanUploadToCloudClipboard" };
        static readonly uint[] PrivacyIds = PrivacyFormats.Select(RegisterClipboardFormat).ToArray();

        public static void MarkPrivate(DataObject data)
        {
            foreach (var format in PrivacyFormats) data.SetData(format, new MemoryStream(new byte[4]), false);
        }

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
            if (pointer == IntPtr.Zero) return false;
            try
            {
                return Marshal.ReadInt32(pointer) == 0;
            }
            finally
            {
                GlobalUnlock(data);
            }
        }

        public static bool TryGet(out string text, out BitmapSource image, out bool isPrivate, bool includeImage = true)
        {
            text = "";
            image = null;
            isPrivate = false;
            for (int attempt = 0; attempt < Attempts; attempt++)
            {
                if (!OpenClipboard(Owner.Handle))
                {
                    Thread.Sleep(50);
                    continue;
                }
                try
                {
                    isPrivate = IsClipboardFormatAvailable(PrivacyIds[0]) || PrivacyIds.Skip(1).Any(format => IsClipboardFormatAvailable(format) && Forbidden(format));
                    text = ReadText();
                    if (includeImage && text.Length == 0) image = ReadImage();
                    return true;
                }
                finally
                {
                    CloseClipboard();
                }
            }
            Log.Write("clipboard stayed busy while reading");
            return false;
        }

        static BitmapSource ReadImage()
        {
            var image = IsClipboardFormatAvailable(PngFormat) ? ClipboardImage.TryDecode(Bytes(PngFormat)) : null;
            if (image == null && IsClipboardFormatAvailable(DeviceIndependentBitmap))
                image = ClipboardImage.TryDecode(ClipboardImage.FromDib(Bytes(DeviceIndependentBitmap)));
            if (image != null) return image;
            var bitmap = GetClipboardData(Bitmap);
            if (bitmap == IntPtr.Zero) return null;
            image = new WriteableBitmap(Imaging.CreateBitmapSourceFromHBitmap(bitmap, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions()));
            image.Freeze();
            return image;
        }

        static byte[] Bytes(uint format)
        {
            var data = GetClipboardData(format);
            if (data == IntPtr.Zero) return new byte[0];
            var pointer = GlobalLock(data);
            if (pointer == IntPtr.Zero) return new byte[0];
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

        static string ReadText()
        {
            var data = GetClipboardData(UnicodeText);
            if (data == IntPtr.Zero) return "";
            var pointer = GlobalLock(data);
            if (pointer == IntPtr.Zero) return "";
            try
            {
                return Marshal.PtrToStringUni(pointer);
            }
            finally
            {
                GlobalUnlock(data);
            }
        }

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

        public static bool TrySet(string text, bool isPrivate = false, int attempts = Attempts)
        {
            for (int attempt = 0; attempt < attempts; attempt++)
            {
                if (!OpenClipboard(Owner.Handle))
                {
                    Thread.Sleep(100);
                    continue;
                }
                try
                {
                    if (!EmptyClipboard()) return false;
                    if (isPrivate && !PrivacyIds.All(format => Place(format, new byte[4]))) return false;
                    var bytes = new byte[(text.Length + 1) * 2];
                    Buffer.BlockCopy(text.ToCharArray(), 0, bytes, 0, text.Length * 2);
                    return Place(UnicodeText, bytes);
                }
                finally
                {
                    CloseClipboard();
                }
            }
            Log.Write("clipboard stayed busy while copying");
            return false;
        }

        static bool Place(uint format, byte[] bytes)
        {
            var memory = GlobalAlloc(Moveable, (UIntPtr)bytes.Length);
            if (memory == IntPtr.Zero) return false;
            var pointer = GlobalLock(memory);
            if (pointer != IntPtr.Zero)
            {
                Marshal.Copy(bytes, 0, pointer, bytes.Length);
                GlobalUnlock(memory);
                if (SetClipboardData(format, memory) != IntPtr.Zero) return true;
            }
            GlobalFree(memory);
            return false;
        }

        public static string TryGet() => TryGet(out var text, out _, out _, includeImage: false) ? text : null;
    }
}
