using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace Duet
{
    static class DiskCache
    {
        const long Cap = 256L * 1024 * 1024;
        public const long PreviewCap = 2L * 1024 * 1024 * 1024;
        public const string PreviewBucket = "previews";
        const string TemporaryPreviews = "preview-temporary";
        static readonly TimeSpan InUse = TimeSpan.FromMinutes(5);
        static readonly TimeSpan Recent = TimeSpan.FromSeconds(10);
        static readonly object Gate = new object();
        static readonly HashSet<string> leftovers = new HashSet<string>();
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
            lock (Gate)
            {
                var path = PathFor(phoneId, bucket, key, extension);
                var file = new FileInfo(path);
                if (!file.Exists) return null;
                if (DateTime.UtcNow - file.LastAccessTimeUtc < TimeSpan.FromSeconds(5)) return path;
                try
                {
                    file.LastAccessTimeUtc = DateTime.UtcNow;
                }
                catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
                {
                    Log.Write("cache: could not mark a file as used, " + Log.Describe(error));
                }
                return path;
            }
        }

        public static string StorePreview(string phoneId, string key, string extension, Func<bool> stillPaired,
            CancellationToken stop, Action<Stream> write, bool allowTemporary = false)
        {
            var path = PathFor(phoneId, PreviewBucket, key, extension);
            var folder = Path.GetDirectoryName(path);
            var partial = path + "." + Guid.NewGuid().ToString("N") + ".part";
            try
            {
                FileStream file;
                lock (Gate)
                {
                    stop.ThrowIfCancellationRequested();
                    if (!stillPaired()) throw new OperationCanceledException();
                    DeleteTemporaryPreview(null);
                    Directory.CreateDirectory(folder);
                    file = new FileStream(partial, FileMode.CreateNew, FileAccess.Write, FileShare.Delete);
                }
                using (file) write(file);
                lock (Gate)
                {
                    stop.ThrowIfCancellationRequested();
                    if (!stillPaired()) throw new OperationCanceledException();
                    var cached = Find(phoneId, PreviewBucket, key, extension);
                    if (cached != null) return cached;
                    var incoming = new FileInfo(partial).Length;
                    if (incoming > PreviewCap)
                    {
                        if (!allowTemporary) throw new IOException("This file is too large to open from the cache. Save a copy instead.");
                        var temporary = Path.Combine(Scope(phoneId), TemporaryPreviews);
                        Directory.CreateDirectory(temporary);
                        return PublishPreview(partial, Path.Combine(temporary, Guid.NewGuid().ToString("N") + extension));
                    }
                    var older = new DirectoryInfo(folder).EnumerateFiles()
                        .Where(entry => entry.Extension != ".part").OrderBy(entry => DateTime.UtcNow - entry.LastAccessTimeUtc < Recent).ThenBy(entry => entry.LastAccessTimeUtc).ToList();
                    var total = older.Sum(entry => entry.Length);
                    foreach (var entry in older)
                    {
                        if (total + incoming <= PreviewCap) break;
                        var length = entry.Length;
                        try
                        {
                            entry.Delete();
                            total -= length;
                        }
                        catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
                        {
                            Log.Write("cache: kept a preview in use, " + Log.Describe(error));
                        }
                    }
                    if (total + incoming > PreviewCap) throw new IOException("There is not enough room in the preview cache");
                    return PublishPreview(partial, path);
                }
            }
            finally
            {
                RemovePreviewFile(partial);
            }
        }

        static string PublishPreview(string partial, string path)
        {
            FileSafety.MarkFromInternet(partial);
            File.SetLastAccessTimeUtc(partial, DateTime.UtcNow);
            File.Move(partial, path);
            return path;
        }

        public static bool IsTemporaryPreview(string path) => path != null && Path.GetFileName(Path.GetDirectoryName(path)) == TemporaryPreviews;

        public static void DeleteTemporaryPreview(string path)
        {
            lock (Gate)
            {
                if (IsTemporaryPreview(path)) leftovers.Add(path);
                leftovers.RemoveWhere(RemovePreviewFile);
            }
        }

        static bool RemovePreviewFile(string path)
        {
            try
            {
                if (File.Exists(path)) File.Delete(path);
                return true;
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
            {
                Log.Write("cache: could not remove a temporary preview, " + Log.Describe(error));
                return false;
            }
        }

        public static void RemoveAbandonedPreviews()
        {
            try
            {
                if (!Directory.Exists(Folder)) return;
                foreach (var phone in Directory.EnumerateDirectories(Folder))
                {
                    var temporary = Path.Combine(phone, TemporaryPreviews);
                    if (Directory.Exists(temporary))
                        foreach (var path in Directory.EnumerateFiles(temporary)) RemovePreviewFile(path);
                    var previews = Path.Combine(phone, PreviewBucket);
                    if (Directory.Exists(previews))
                        foreach (var path in Directory.EnumerateFiles(previews, "*.part")) RemovePreviewFile(path);
                }
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
            {
                Log.Write("cache: could not scan abandoned previews, " + Log.Describe(error));
            }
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

        public static FileStream OpenShared(string path) => new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);

        public static void Clear(string phoneId)
        {
            lock (Gate)
            {
                try
                {
                    if (!Directory.Exists(Scope(phoneId))) return;
                    foreach (var path in Directory.EnumerateFiles(Scope(phoneId), "*", SearchOption.AllDirectories)) RemovePreviewFile(path);
                    Directory.Delete(Scope(phoneId), true);
                }
                catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
                {
                    Log.Write("cache: could not clear a forgotten phone's files, " + Log.Describe(error));
                }
            }
        }

        static void Trim()
        {
            var files = new DirectoryInfo(Folder).EnumerateDirectories()
                .SelectMany(phone => phone.EnumerateDirectories().Where(bucket => bucket.Name != PreviewBucket && bucket.Name != TemporaryPreviews)
                    .SelectMany(bucket => bucket.EnumerateFiles()))
                .Where(file => file.Extension != ".part").OrderBy(file => file.LastAccessTimeUtc).ToList();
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
