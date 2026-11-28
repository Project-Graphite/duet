using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Duet
{
    static class Images
    {
        const int MaxSide = 16384;
        const long MaxPixels = 64L * 1024 * 1024;

        public static bool Unreadable(Exception error) =>
            error is NotSupportedException || error is FormatException || error is IOException || error is InvalidDataException || error is COMException
            || error is ArgumentException || error is InvalidOperationException || error is UnauthorizedAccessException || error is OverflowException;

        public static void Verify(Stream stream)
        {
            var frame = BitmapDecoder.Create(stream, BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None).Frames[0];
            if (frame.PixelWidth > MaxSide || frame.PixelHeight > MaxSide || (long)frame.PixelWidth * frame.PixelHeight > MaxPixels)
                throw new InvalidDataException("The picture is " + frame.PixelWidth + " by " + frame.PixelHeight + " pixels, more than Duet decodes");
            stream.Position = 0;
        }

        public static Task<ImageSource> Decode(byte[] bytes, int width) => Task.Run(() => Load(new MemoryStream(bytes), width));

        public static Task<ImageSource> Decode(string path, int width) => Task.Run(() => Load(new MemoryStream(File.ReadAllBytes(path)), width));

        static ImageSource Load(Stream stream, int width)
        {
            using (stream)
            {
                Verify(stream);
                var image = new BitmapImage();
                image.BeginInit();
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                if (width > 0) image.DecodePixelWidth = width;
                image.StreamSource = stream;
                image.EndInit();
                image.Freeze();
                return image;
            }
        }
    }
}
