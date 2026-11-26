using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Interop;

namespace Duet.E2E
{
    sealed class ClipboardSnapshot : IDisposable
    {
        const uint EnhancedMetafile = 14;
        const uint Moveable = 2;
        static readonly uint[] GdiHandleFormats = { 2, 3, 9, 0x80, 0x82, 0x83, 0x8E };
        static readonly uint[][] SynthesisFamilies = { new uint[] { 1, 7, 13, 16 }, new uint[] { 2, 8, 17 }, new uint[] { 3, 14 } };

        readonly HwndSource owner = new HwndSource(0, 0, 0, 0, 0, "Duet E2E clipboard", IntPtr.Zero);
        readonly List<KeyValuePair<uint, byte[]>> saved = new List<KeyValuePair<uint, byte[]>>();

        public readonly List<string> Lost = new List<string>();

        public ClipboardSnapshot()
        {
            Open();
            try
            {
                for (var format = EnumClipboardFormats(0); format != 0; format = EnumClipboardFormats(format))
                {
                    if (SynthesisFamilies.Any(family => family.Contains(format) && saved.Any(entry => family.Contains(entry.Key)))) continue;
                    var bytes = Read(format);
                    if (bytes == null) Lost.Add(Name(format));
                    else saved.Add(new KeyValuePair<uint, byte[]>(format, bytes));
                }
            }
            finally
            {
                CloseClipboard();
            }
        }

        static byte[] Read(uint format)
        {
            if (Array.IndexOf(GdiHandleFormats, format) >= 0 || (format >= 0x200 && format <= 0x3FF)) return null;
            var handle = GetClipboardData(format);
            if (handle == IntPtr.Zero) return null;
            if (format == EnhancedMetafile)
            {
                var bits = new byte[GetEnhMetaFileBits(handle, 0, null)];
                GetEnhMetaFileBits(handle, (uint)bits.Length, bits);
                return bits;
            }
            var pointer = GlobalLock(handle);
            if (pointer == IntPtr.Zero) return null;
            try
            {
                var bytes = new byte[(long)GlobalSize(handle)];
                Marshal.Copy(pointer, bytes, 0, bytes.Length);
                return bytes;
            }
            finally
            {
                GlobalUnlock(handle);
            }
        }

        public void Restore()
        {
            Open();
            try
            {
                EmptyClipboard();
                foreach (var entry in saved)
                {
                    if (entry.Key == EnhancedMetafile)
                    {
                        var metafile = SetEnhMetaFileBits((uint)entry.Value.Length, entry.Value);
                        if (SetClipboardData(entry.Key, metafile) != IntPtr.Zero) continue;
                        DeleteEnhMetaFile(metafile);
                    }
                    else
                    {
                        var memory = GlobalAlloc(Moveable, (UIntPtr)entry.Value.Length);
                        Marshal.Copy(entry.Value, 0, GlobalLock(memory), entry.Value.Length);
                        GlobalUnlock(memory);
                        if (SetClipboardData(entry.Key, memory) != IntPtr.Zero) continue;
                        GlobalFree(memory);
                    }
                    Lost.Add(Name(entry.Key));
                }
            }
            finally
            {
                CloseClipboard();
            }
        }

        void Open()
        {
            for (var attempt = 0; !OpenClipboard(owner.Handle); attempt++)
            {
                if (attempt == 20) throw new InvalidOperationException("Another app kept the clipboard open for 2 s.");
                Thread.Sleep(100);
            }
        }

        static string Name(uint format)
        {
            var name = new StringBuilder(256);
            return GetClipboardFormatName(format, name, name.Capacity) > 0 ? name.ToString() : "format " + format;
        }

        public void Dispose() => owner.Dispose();

        [DllImport("user32.dll", SetLastError = true)]
        static extern bool OpenClipboard(IntPtr window);

        [DllImport("user32.dll")]
        static extern bool CloseClipboard();

        [DllImport("user32.dll")]
        static extern bool EmptyClipboard();

        [DllImport("user32.dll")]
        static extern uint EnumClipboardFormats(uint format);

        [DllImport("user32.dll")]
        static extern IntPtr GetClipboardData(uint format);

        [DllImport("user32.dll")]
        static extern IntPtr SetClipboardData(uint format, IntPtr data);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern int GetClipboardFormatName(uint format, StringBuilder name, int maxCount);

        [DllImport("kernel32.dll")]
        static extern IntPtr GlobalAlloc(uint flags, UIntPtr bytes);

        [DllImport("kernel32.dll")]
        static extern IntPtr GlobalLock(IntPtr memory);

        [DllImport("kernel32.dll")]
        static extern bool GlobalUnlock(IntPtr memory);

        [DllImport("kernel32.dll")]
        static extern UIntPtr GlobalSize(IntPtr memory);

        [DllImport("kernel32.dll")]
        static extern IntPtr GlobalFree(IntPtr memory);

        [DllImport("gdi32.dll")]
        static extern uint GetEnhMetaFileBits(IntPtr metafile, uint size, byte[] bits);

        [DllImport("gdi32.dll")]
        static extern IntPtr SetEnhMetaFileBits(uint size, byte[] bits);

        [DllImport("gdi32.dll")]
        static extern bool DeleteEnhMetaFile(IntPtr metafile);
    }
}
