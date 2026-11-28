using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace Duet
{
    static class DiskCache
    {
        const long Cap = 256L * 1024 * 1024;
        static readonly TimeSpan InUse = TimeSpan.FromMinutes(5);
        static readonly object Gate = new object();
        static long written;

        static string Folder => Path.Combine(Log.DataDir, "cache");

        static string Hash(string text, int length)
        {
            using (var sha = SHA256.Create()) return TlsChannel.Hex(sha.ComputeHash(Encoding.UTF8.GetBytes(text))).Substring(0, length);
        }

        static string Scope(string phoneId) => Path.Combine(Folder, Hash(phoneId ?? "", 16));

        public static string PathFor(string phoneId, string bucket, string key, string extension) => Path.Combine(Scope(phoneId), bucket, Hash(key, 32) + extension);

        public static string Find(string phoneId, string bucket, string key, string extension)
        {
            var path = PathFor(phoneId, bucket, key, extension);
            if (!File.Exists(path)) return null;
            try
            {
                File.SetLastAccessTimeUtc(path, DateTime.UtcNow);
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
            {
                Log.Write("cache: could not mark a file as used, " + Log.Describe(error));
            }
            return path;
        }

        public static string Store(string phoneId, string bucket, string key, string extension, Action<Stream> write)
        {
            var path = PathFor(phoneId, bucket, key, extension);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var partial = path + "." + Guid.NewGuid().ToString("N") + ".part";
            try
            {
                using (var file = File.Create(partial)) write(file);
                lock (Gate)
                {
                    if (File.Exists(path)) File.Replace(partial, path, null);
                    else File.Move(partial, path);
                    FileSafety.MarkFromInternet(path);
                    written += new FileInfo(path).Length;
                    if (written > Cap / 8)
                    {
                        written = 0;
                        Trim();
                    }
                }
                return path;
            }
            finally
            {
                File.Delete(partial);
            }
        }

        public static void Clear(string phoneId)
        {
            lock (Gate)
            {
                try
                {
                    if (Directory.Exists(Scope(phoneId))) Directory.Delete(Scope(phoneId), true);
                }
                catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
                {
                    Log.Write("cache: could not clear a forgotten phone's files, " + Log.Describe(error));
                }
            }
        }

        static void Trim()
        {
            var files = new DirectoryInfo(Folder).GetFiles("*", SearchOption.AllDirectories).OrderBy(file => file.LastAccessTimeUtc).ToList();
            var total = files.Sum(file => file.Length);
            foreach (var file in files)
            {
                if (total <= Cap) return;
                if (DateTime.UtcNow - new[] { file.LastAccessTimeUtc, file.LastWriteTimeUtc }.Max() < InUse) continue;
                try
                {
                    total -= file.Length;
                    file.Delete();
                }
                catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
                {
                    Log.Write("cache: kept a file in use, " + Log.Describe(error));
                }
            }
        }
    }
}
