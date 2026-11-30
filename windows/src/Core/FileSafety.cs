using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Duet
{
    static class FileSafety
    {
        public const long MaxDownload = 4L * 1024 * 1024 * 1024;

        static readonly HashSet<string> RunnableExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".exe", ".com", ".scr", ".pif", ".bat", ".cmd", ".lnk", ".url", ".hta", ".js", ".jse", ".vbs", ".vbe", ".wsf", ".wsh", ".msi", ".msp", ".msc",
            ".ps1", ".psm1", ".reg", ".cpl", ".jar", ".dll", ".appx", ".msix", ".appinstaller", ".application", ".gadget", ".inf", ".scf", ".chm", ".iso", ".vhd", ".vhdx"
        };

        static readonly Dictionary<string, string> Extensions = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "image/jpeg", ".jpg" }, { "image/jpg", ".jpg" }, { "image/png", ".png" }, { "image/gif", ".gif" }, { "image/webp", ".webp" }, { "image/heic", ".heic" },
            { "image/heif", ".heif" }, { "image/avif", ".avif" }, { "image/bmp", ".bmp" }, { "video/mp4", ".mp4" }, { "video/3gpp", ".3gp" }, { "video/webm", ".webm" },
            { "video/quicktime", ".mov" }, { "video/x-matroska", ".mkv" }, { "video/x-msvideo", ".avi" },
            { "video/mpeg", ".mpeg" }, { "video/x-ms-wmv", ".wmv" }, { "video/3gpp2", ".3g2" }, { "video/x-m4v", ".m4v" }
        };

        [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)]
        static extern bool AssocIsDangerous(string extension);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr security, uint disposition, uint flags, IntPtr template);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool GetDiskFreeSpaceEx(string folder, out ulong available, out ulong total, out ulong free);

        public static string ExtensionOf(string mime) => mime != null && Extensions.TryGetValue(mime.Trim(), out var extension) ? extension : ".bin";

        public static bool IsDangerous(string name)
        {
            var extension = Path.GetExtension(name);
            if (extension.Length == 0 || RunnableExtensions.Contains(extension)) return true;
            try
            {
                return AssocIsDangerous(extension);
            }
            catch (Exception error) when (error is EntryPointNotFoundException || error is DllNotFoundException)
            {
                return false;
            }
        }

        public static void MarkFromInternet(string path)
        {
            try
            {
                using (var handle = CreateFile(path + ":Zone.Identifier", 0x40000000, 7, IntPtr.Zero, 2, 0, IntPtr.Zero))
                {
                    if (handle.IsInvalid) throw new Win32Exception(Marshal.GetLastWin32Error());
                    var text = Encoding.ASCII.GetBytes("[ZoneTransfer]\r\nZoneId=3\r\n");
                    using (var stream = new FileStream(handle, FileAccess.Write)) stream.Write(text, 0, text.Length);
                }
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException || error is Win32Exception)
            {
                Log.Write("mark of the web: " + Log.Describe(error));
            }
        }

        public static void EnsureRoom(string folder, long size)
        {
            if (size > MaxDownload) throw new IOException("The phone offered " + size + " bytes, more than the 4 GiB Duet accepts");
            if (GetDiskFreeSpaceEx(Path.GetFullPath(folder) + Path.DirectorySeparatorChar, out var available, out _, out _) && (ulong)size > available)
                throw new IOException("There is not enough free space on that drive for " + size / 1000000 + " MB");
        }
    }
}
