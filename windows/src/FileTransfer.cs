using System;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;

namespace Duet
{
    static class FileTransfer
    {
        static readonly Guid DownloadsFolderId = new Guid("374DE290-123F-4565-9164-39C4925E467B");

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

        public static string Fetch(PairedPhone phone, string pcId, IPAddress host, int port, string id, string name, long size)
        {
            Directory.CreateDirectory(ReceiveFolder);
            var target = UniquePath(ReceiveFolder, SafeName(name));
            var partial = target + ".part";
            using (var channel = TlsChannel.Open(host, port, phone.Fingerprint, 10000))
            {
                channel.WriteLine(Json.Message("fileGet", "pcId", pcId, "token", phone.Token, "id", id));
                using (var file = File.Create(partial))
                {
                    var buffer = new byte[81920];
                    long remaining = size;
                    while (remaining > 0)
                    {
                        var read = channel.Stream.Read(buffer, 0, (int)Math.Min(buffer.Length, remaining));
                        if (read <= 0) throw new IOException("The phone stopped sending " + name + " with " + remaining + " bytes left");
                        file.Write(buffer, 0, read);
                        remaining -= read;
                    }
                }
            }
            File.Move(partial, target);
            return target;
        }

        public static string Send(PairedPhone phone, string pcId, IPAddress host, int port, string path)
        {
            var info = new FileInfo(path);
            using (var channel = TlsChannel.Open(host, port, phone.Fingerprint, 10000))
            {
                channel.WriteLine(Json.Message("filePut", "pcId", pcId, "token", phone.Token, "name", info.Name, "size", info.Length, "mime", System.Web.MimeMapping.GetMimeMapping(info.Name)));
                using (var file = info.OpenRead()) file.CopyTo(channel.Stream, 81920);
                channel.Stream.Flush();
                var reply = Json.Read(channel.ReadLine() ?? "{}");
                if (reply?.Str("t") != "fileSaved") throw new IOException("The phone did not save " + info.Name + ": " + (reply?.Str("reason") ?? "no answer"));
                return reply.Str("name") ?? info.Name;
            }
        }

        static string SafeName(string name)
        {
            var clean = Path.GetFileName(name ?? "");
            foreach (var invalid in Path.GetInvalidFileNameChars()) clean = clean.Replace(invalid, '_');
            return string.IsNullOrWhiteSpace(clean) ? "file" : clean;
        }

        static string UniquePath(string folder, string name)
        {
            var path = Path.Combine(folder, name);
            var stem = Path.GetFileNameWithoutExtension(name);
            var extension = Path.GetExtension(name);
            for (int i = 1; File.Exists(path) || File.Exists(path + ".part"); i++) path = Path.Combine(folder, stem + " (" + i + ")" + extension);
            return path;
        }
    }
}
