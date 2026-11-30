using System;
using System.Windows;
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
        const int PreviewSide = 2560;

        public static bool Unreadable(Exception error) =>
            error is NotSupportedException || error is FormatException || error is IOException || error is InvalidDataException || error is COMException
            || error is ArgumentException || error is InvalidOperationException || error is UnauthorizedAccessException || error is OverflowException;

        public static Size Verify(Stream stream)
        {
            var frame = BitmapDecoder.Create(stream, BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None).Frames[0];
            if (frame.PixelWidth > MaxSide || frame.PixelHeight > MaxSide || (long)frame.PixelWidth * frame.PixelHeight > MaxPixels)
                throw new InvalidDataException("The picture is " + frame.PixelWidth + " by " + frame.PixelHeight + " pixels, more than Duet decodes");
            stream.Position = 0;
            return new Size(frame.PixelWidth, frame.PixelHeight);
        }

        public static Task<ImageSource> Decode(byte[] bytes, int width) => Task.Run(() => Load(new MemoryStream(bytes), width));

        public static Task<ImageSource> Decode(string path, int width, bool preview = false) => Task.Run(() => Load(DiskCache.OpenShared(path), width, preview));

        static ushort? Query(BitmapMetadata metadata, string query)
        {
            try
            {
                return metadata.GetQuery(query) as ushort?;
            }
            catch (Exception error) when (Unreadable(error))
            {
                return null;
            }
        }

        static int Orientation(Stream stream)
        {
            try
            {
                var metadata = BitmapDecoder.Create(stream, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None).Frames[0].Metadata as BitmapMetadata;
                if (metadata == null) return 1;
                foreach (var query in new[] { "/app1/ifd/{ushort=274}", "/ifd/{ushort=274}", "/eXIf/ifd/{ushort=274}" })
                    if (Query(metadata, query) is ushort orientation) return orientation;
                return 1;
            }
            catch (Exception error) when (Unreadable(error))
            {
                return 1;
            }
            finally
            {
                stream.Position = 0;
            }
        }

        static ImageSource Load(Stream stream, int width, bool preview = false)
        {
            using (stream)
            {
                var pixels = Verify(stream);
                var orientation = preview ? Orientation(stream) : 1;
                var image = new BitmapImage();
                image.BeginInit();
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                if (width > 0) image.DecodePixelWidth = width;
                else if (preview && pixels.Width >= pixels.Height && pixels.Width > PreviewSide) image.DecodePixelWidth = PreviewSide;
                else if (preview && pixels.Height > PreviewSide) image.DecodePixelHeight = PreviewSide;
                image.StreamSource = stream;
                image.EndInit();
                image.Freeze();
                if (orientation < 2 || orientation > 8) return image;
                var transform = new TransformGroup();
                if (orientation == 2 || orientation == 4 || orientation == 5 || orientation == 7)
                    transform.Children.Add(new ScaleTransform(-1, 1));
                transform.Children.Add(new RotateTransform(
                    orientation == 3 || orientation == 4 ? 180 : orientation == 6 || orientation == 7 ? 90 : orientation == 5 || orientation == 8 ? 270 : 0));
                var oriented = new TransformedBitmap(image, transform);
                oriented.Freeze();
                return oriented;
            }
        }
    }
}
