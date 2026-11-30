using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media;
using Windows.Data.Pdf;
using Windows.Storage.Streams;

namespace Duet
{
    enum PreviewKind { Picture, Media, Text, Pdf, Other }

    sealed class PreviewSizeChanged : IOException
    {
        public PreviewSizeChanged(long size) => Size = size;

        public long Size { get; }
    }

    sealed class PreviewFile
    {
        public const long Large = 300L * 1000 * 1000;
        public const int TextLimit = 256 * 1024;
        public const int LineLimit = 2000;
        static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);

        public string Key;
        public string Extension;
        public string Name;
        public long Size;
        public DateTime? Modified;
        public PreviewKind Kind;
        public bool Sniff;
        public bool HasThumbnail;
        public Func<Task<ImageSource>> Poster;
        public Func<bool, Dictionary<string, object>> Request;
        public Func<string, bool, string> FindExisting;

        public static PreviewKind KindOf(string extension)
        {
            switch (extension.ToLowerInvariant())
            {
                case ".jpg": case ".jpeg": case ".png": case ".webp": case ".gif": case ".bmp": case ".heic": case ".heif":
                    return PreviewKind.Picture;
                case ".mp4": case ".mkv": case ".webm": case ".mov": case ".3gp":
                case ".mp3": case ".m4a": case ".ogg": case ".wav": case ".flac": case ".aac": case ".opus":
                    return PreviewKind.Media;
                case ".txt": case ".md": case ".log": case ".csv": case ".tsv": case ".json": case ".xml":
                case ".yaml": case ".yml": case ".ini": case ".toml": case ".cfg": case ".html": case ".css":
                case ".js": case ".ts": case ".jsx": case ".tsx": case ".cs": case ".java": case ".kt": case ".py":
                case ".c": case ".h": case ".cpp": case ".rs": case ".go": case ".rb": case ".sh": case ".ps1":
                    return PreviewKind.Text;
                case ".pdf":
                    return PreviewKind.Pdf;
                default:
                    return PreviewKind.Other;
            }
        }

        public static string SafeExtension(string name)
        {
            var extension = Path.GetExtension(name);
            return extension.Length == 0 || extension.Length > 16 || extension.Equals(".part", StringComparison.OrdinalIgnoreCase) ? ".bin" : extension;
        }

        public bool PrefixOnly => Kind == PreviewKind.Text || Sniff;

        public string Cached(string phoneId, bool thumbnail)
        {
            var prefix = PrefixOnly;
            return FindExisting?.Invoke(phoneId, thumbnail) ??
                DiskCache.Find(phoneId, DiskCache.PreviewBucket, CacheKey(thumbnail, prefix), thumbnail ? ".jpg" : Extension);
        }

        string CacheKey(bool thumbnail, bool prefix) => Key + (thumbnail ? "|thumb" : prefix ? "|prefix" : "|full");

        public string Fetch(PhoneLink link, PairedPhone phone, bool thumbnail, long approvedSize, CancellationToken stop,
            Action<long, long> progress, bool allowTemporary = false)
        {
            var prefix = PrefixOnly;
            return DiskCache.StorePreview(phone.Id, CacheKey(thumbnail, prefix), thumbnail ? ".jpg" : Extension,
                () => ReferenceEquals(link.Phone, phone), stop, target =>
                {
                    long total = 0;
                    long last = 0;
                    PhoneTransfer.Fetch(link, Request(thumbnail), new ProgressStream(target, done =>
                    {
                        if (last > 0 && done < total && done - last < total / 100) return;
                        last = done;
                        progress?.Invoke(done, total);
                    }),
                        thumbnail ? 256 * 1024 : FileSafety.MaxDownload, size =>
                        {
                            if (!thumbnail && !prefix && size > Large && size > approvedSize) throw new PreviewSizeChanged(size);
                            total = prefix ? Math.Min(size, TextLimit) : size;
                            if (!allowTemporary && total > DiskCache.PreviewCap) throw new IOException("This file is too large to open from the cache. Save a copy instead.");
                            FileSafety.EnsureRoom(Log.DataDir, total);
                            progress?.Invoke(0, total);
                        }, stop, prefix ? TextLimit : long.MaxValue, phone);
                }, allowTemporary);
        }

        public static string BreakLongLines(string text)
        {
            if (text == null) return null;
            var result = new StringBuilder(text.Length + text.Length / LineLimit);
            var column = 0;
            foreach (var character in text)
            {
                if (character == '\n') column = 0;
                else if (++column > LineLimit)
                {
                    result.Append('\n');
                    column = 1;
                }
                result.Append(character);
            }
            return result.ToString();
        }

        public static string ReadText(string path, bool known)
        {
            using (var file = DiskCache.OpenShared(path))
            {
                var bytes = new byte[(int)Math.Min(file.Length, TextLimit)];
                for (var offset = 0; offset < bytes.Length;)
                {
                    var read = file.Read(bytes, offset, bytes.Length - offset);
                    if (read == 0) throw new EndOfStreamException();
                    offset += read;
                }
                foreach (var value in bytes)
                    if (value == 0 || !known && value < 32 && value != 9 && value != 10 && value != 13 && value != 12)
                        return null;
                if (bytes.Length == 0 && !known) return null;
                try
                {
                    var chars = new char[bytes.Length];
                    var count = Utf8.GetDecoder().GetChars(bytes, 0, bytes.Length, chars, 0, bytes.Length < TextLimit);
                    return new string(chars, 0, count).TrimStart('\uFEFF');
                }
                catch (DecoderFallbackException)
                {
                    return known ? Encoding.Default.GetString(bytes) : null;
                }
            }
        }

        public static async Task<List<ImageSource>> ReadPdf(string path, CancellationToken stop)
        {
            var pages = new List<ImageSource>();
            using (var file = DiskCache.OpenShared(path))
            using (var random = file.AsRandomAccessStream())
            {
                var document = await PdfDocument.LoadFromStreamAsync(random).AsTask(stop).ConfigureAwait(false);
                for (uint index = 0; index < Math.Min(3u, document.PageCount); index++)
                {
                    stop.ThrowIfCancellationRequested();
                    using (var page = document.GetPage(index))
                    using (var bitmap = new InMemoryRandomAccessStream())
                    {
                        var scale = Math.Min(1, 1200 / Math.Max(page.Size.Width, page.Size.Height));
                        await page.RenderToStreamAsync(bitmap, new PdfPageRenderOptions
                        {
                            DestinationWidth = (uint)Math.Max(1, page.Size.Width * scale),
                            DestinationHeight = (uint)Math.Max(1, page.Size.Height * scale)
                        }).AsTask(stop).ConfigureAwait(false);
                        bitmap.Seek(0);
                        using (var stream = bitmap.AsStream())
                        using (var bytes = new MemoryStream())
                        {
                            await stream.CopyToAsync(bytes, 81920, stop).ConfigureAwait(false);
                            pages.Add(await Images.Decode(bytes.ToArray(), 0).ConfigureAwait(false));
                        }
                    }
                }
            }
            if (pages.Count == 0) throw new InvalidDataException("The PDF has no pages");
            return pages;
        }
    }
}
