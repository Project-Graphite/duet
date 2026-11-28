using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Duet
{
    sealed class ClipImage
    {
        public byte[] Png;
        public string Hash;
        public BitmapSource Image;
    }

    static class ClipboardImage
    {
        const int Attempts = 10;

        public static BitmapSource Decode(byte[] png)
        {
            var stream = new MemoryStream(png);
            Images.Verify(stream);
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
            image.StreamSource = stream;
            image.EndInit();
            image.Freeze();
            return image;
        }

        public static BitmapSource TryDecode(byte[] bytes)
        {
            try
            {
                return Decode(bytes);
            }
            catch (Exception error) when (Images.Unreadable(error))
            {
                Log.Write("clipboard image could not be read: " + Log.Describe(error));
                return null;
            }
        }

        public static byte[] FromDib(byte[] dib)
        {
            if (dib.Length < 40) return dib;
            var headerSize = BitConverter.ToInt32(dib, 0);
            var colours = BitConverter.ToInt32(dib, 32);
            var bitCount = BitConverter.ToInt16(dib, 14);
            var masks = BitConverter.ToInt32(dib, 16) == 3 && headerSize == 40 ? 12 : 0;
            var palette = colours != 0 ? colours * 4 : bitCount <= 8 ? (1 << bitCount) * 4 : 0;
            var bitmap = new byte[14 + dib.Length];
            bitmap[0] = (byte)'B';
            bitmap[1] = (byte)'M';
            BitConverter.GetBytes(bitmap.Length).CopyTo(bitmap, 2);
            BitConverter.GetBytes(14 + headerSize + masks + palette).CopyTo(bitmap, 10);
            dib.CopyTo(bitmap, 14);
            return bitmap;
        }

        public static string Hash(BitmapSource image)
        {
            var converted = new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0);
            var stride = converted.PixelWidth * 4;
            var rows = Math.Max(1, (1 << 20) / stride);
            var band = new byte[stride * Math.Min(rows, converted.PixelHeight)];
            using (var sha = SHA256.Create())
            {
                for (var top = 0; top < converted.PixelHeight; top += rows)
                {
                    var height = Math.Min(rows, converted.PixelHeight - top);
                    converted.CopyPixels(new Int32Rect(0, top, converted.PixelWidth, height), band, stride, 0);
                    sha.TransformBlock(band, 0, stride * height, null, 0);
                }
                sha.TransformFinalBlock(new byte[0], 0, 0);
                return converted.PixelWidth + "x" + converted.PixelHeight + ":" + Convert.ToBase64String(sha.Hash);
            }
        }

        static byte[] Png(BitmapSource image)
        {
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(image));
            using (var memory = new MemoryStream())
            {
                encoder.Save(memory);
                return memory.ToArray();
            }
        }

        public static ClipImage Encode(BitmapSource image, int limit)
        {
            var clip = new ClipImage { Hash = Hash(image) };
            var scale = 1.0;
            while (true)
            {
                var scaled = scale < 1 ? new TransformedBitmap(image, new ScaleTransform(scale, scale)) : image;
                var png = Png(scaled);
                if (png.Length <= limit)
                {
                    clip.Png = png;
                    return clip;
                }
                if (Math.Min(scaled.PixelWidth, scaled.PixelHeight) < 32) return clip;
                scale *= Math.Min(0.9, Math.Sqrt((double)limit / png.Length) * 0.9);
            }
        }

        public static BitmapSource TryGet()
        {
            for (int attempt = 0; attempt < Attempts; attempt++)
            {
                try
                {
                    if (!Clipboard.ContainsImage()) return null;
                    var copy = new WriteableBitmap(Clipboard.GetImage());
                    copy.Freeze();
                    return copy;
                }
                catch (COMException error)
                {
                    Log.Write("clipboard busy while reading a picture: " + Log.Describe(error));
                    Thread.Sleep(100);
                }
            }
            return null;
        }

        public static bool TrySet(ClipImage clip)
        {
            var data = new DataObject();
            data.SetImage(clip.Image);
            data.SetData("PNG", new MemoryStream(clip.Png));
            for (int attempt = 0; attempt < Attempts; attempt++)
            {
                try
                {
                    Clipboard.SetDataObject(data, true);
                    return true;
                }
                catch (COMException error)
                {
                    Log.Write("clipboard busy while copying a picture: " + Log.Describe(error));
                    Thread.Sleep(100);
                }
            }
            return false;
        }
    }
}
