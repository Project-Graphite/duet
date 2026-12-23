using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Runtime.InteropServices;

namespace Duet
{
    static class FileTransfer
    {
        public static string FormatSize(long size) => size < 1000 ? size + " B" : size < 1000000 ? (size / 1e3).ToString("0") + " KB"
            : size < 1000000000 ? (size / 1e6).ToString("0.0") + " MB" : (size / 1e9).ToString("0.0") + " GB";

        static readonly Guid DownloadsFolderId = new Guid("374DE290-123F-4565-9164-39C4925E467B");
        static readonly object OneAtATime = new object();

        [DllImport("shell32.dll")]
        static extern int SHGetKnownFolderPath([MarshalAs(UnmanagedType.LPStruct)] Guid folderId, uint flags, IntPtr token, out IntPtr path);

        public static string ReceiveFolder
        {
            get
            {
                Marshal.ThrowExceptionForHR(SHGetKnownFolderPath(DownloadsFolderId, 0, IntPtr.Zero, out var pointer));
                try
                {
                    return Path.Combine(Marshal.PtrToStringUni(pointer), "Duet");
                }
                finally
                {
                    Marshal.FreeCoTaskMem(pointer);
                }
            }
        }

        public static string Fetch(PairedPhone phone, string pcId, TransferRoute route, string id, string name, long size, Action<long> moved)
        {
            lock (OneAtATime)
            {
                var folder = ReceiveFolder;
                Directory.CreateDirectory(folder);
                FileSafety.EnsureRoom(folder, size);
                var file = Reserve(folder, SafeName(name), out var target);
                var partial = target + ".part";
                try
                {
                    long got = 0;
                    using (file)
                        route.Run(() => got, (channel, again) =>
                        {
                            channel.WriteLine(Json.Message("fileGet", "pcId", pcId, "token", phone.Token, "id", id, "from", got));
                            var buffer = new byte[81920];
                            for (var start = got; got < size;)
                            {
                                var read = channel.Stream.Read(buffer, 0, (int)Math.Min(buffer.Length, size - got));
                                if (read <= 0) throw new IOException(got == 0 ? "The phone no longer has " + name + " ready. Share it again from the phone." : "The phone stopped sending " + name + " with " + (size - got) + " bytes left");
                                if (got == start && Rejection(buffer, read) is string reason) throw new TransferRefused(reason);
                                TransferRoute.Locally(() => file.Write(buffer, 0, read));
                                got += read;
                                moved(got);
                            }
                            return got;
                        });
                    File.Move(partial, target);
                    FileSafety.MarkFromInternet(target);
                    return target;
                }
                catch
                {
                    File.Delete(partial);
                    throw;
                }
            }
        }

        public static string Send(PairedPhone phone, string pcId, TransferRoute route, string path, Action<long> moved)
        {
            lock (OneAtATime)
            {
                var info = new FileInfo(path);
                using (var file = info.OpenRead())
                {
                    var reply = PhoneTransfer.Put(route, Json.Message("filePut", "pcId", pcId, "token", phone.Token, "name", info.Name, "size", info.Length, "mime", System.Web.MimeMapping.GetMimeMapping(info.Name)), file, moved);
                    var reason = reply?.Str("t") == "fileSaved" ? null : reply?.Str("reason") ?? "no answer";
                    if (reason == "disconnected" || reason == "no-session") throw new TransferRefused(reason);
                    if (reason == "storage-permission") throw new IOException("Allow Storage for Duet on the phone, then send " + info.Name + " again.");
                    if (reason == "save-failed") throw new IOException("The phone couldn't save " + info.Name + ". Its storage may be full.");
                    if (reason != null) throw new IOException("The phone did not save " + info.Name + ": " + reason);
                    return reply.Str("name") ?? info.Name;
                }
            }
        }

        public static string Download(string folder, string name, Action<Stream> write)
        {
            Directory.CreateDirectory(folder);
            var file = Reserve(folder, SafeName(name), out var target);
            var partial = target + ".part";
            try
            {
                using (file) write(file);
                File.Move(partial, target);
                FileSafety.MarkFromInternet(target);
                return target;
            }
            catch
            {
                File.Delete(partial);
                throw;
            }
        }

        static string Rejection(byte[] buffer, int length)
        {
            var end = Array.IndexOf(buffer, (byte)'\n', 0, Math.Min(length, 200));
            if (end < 0 || buffer[0] != '{') return null;
            try
            {
                var message = Json.Read(Encoding.UTF8.GetString(buffer, 0, end));
                return message?.Str("t") == "rejected" ? message.Str("reason") ?? "refused" : null;
            }
            catch (ArgumentException)
            {
                return null;
            }
        }

        public static string SafeName(string name)
        {
            var clean = new string((name ?? "").Where(character => char.GetUnicodeCategory(character) != UnicodeCategory.Format).ToArray());
            foreach (var invalid in Path.GetInvalidFileNameChars()) clean = clean.Replace(invalid, '_');
            clean = clean.Trim(' ', '.');
            if (Regex.IsMatch(clean, @"^(CON|PRN|AUX|NUL|COM[1-9¹²³]|LPT[1-9¹²³])\s*(\..*)?$", RegexOptions.IgnoreCase)) clean = "_" + clean;
            return clean.Length == 0 ? "file" : clean;
        }

        static FileStream Reserve(string folder, string name, out string target)
        {
            var stem = Path.GetFileNameWithoutExtension(name);
            var extension = Path.GetExtension(name);
            for (int i = 0; ; i++)
            {
                target = Path.Combine(folder, i == 0 ? name : stem + " (" + i + ")" + extension);
                if (File.Exists(target)) continue;
                try
                {
                    return new FileStream(target + ".part", FileMode.CreateNew, FileAccess.Write);
                }
                catch (IOException) when (File.Exists(target + ".part"))
                {
                    continue;
                }
            }
        }
    }
}
