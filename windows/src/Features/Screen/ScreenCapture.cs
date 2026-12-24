using System;
using System.Diagnostics;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Duet
{
    static class ScreenCapture
    {
        public static string PicturesFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Duet");

        public static string VideosFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "Duet");

        public static string NewPath(string folder, string kind, string extension)
        {
            Directory.CreateDirectory(folder);
            var stem = Path.Combine(folder, "Duet " + kind + " " + DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss"));
            var path = stem + extension;
            for (var copy = 2; File.Exists(path); copy++) path = stem + " (" + copy + ")" + extension;
            return path;
        }

        public static BitmapSource Frame(uint width, uint height, IntPtr pixels)
        {
            var stride = (int)width * 4;
            var image = BitmapSource.Create((int)width, (int)height, 96, 96, PixelFormats.Bgr32, null, pixels, stride * (int)height, stride);
            image.Freeze();
            return image;
        }

        public static void Announce(string title, string text, string path, string image)
        {
            Toasts.Show(new Toast
            {
                Tone = ToastTone.Done,
                Tag = "capture",
                Title = title,
                Text = text,
                Image = image,
                Buttons = { new ToastButton { Id = "open", Label = "Open" }, new ToastButton { Id = "folder", Label = "Show in folder" } },
                Activated = (button, reply) =>
                {
                    if (button == "folder") Process.Start("explorer.exe", "/select,\"" + path + "\"")?.Dispose();
                    else Process.Start(new ProcessStartInfo(path) { UseShellExecute = true })?.Dispose();
                }
            });
        }

        public static byte[] Png(BitmapSource image)
        {
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(image));
            using (var memory = new MemoryStream())
            {
                encoder.Save(memory);
                return memory.ToArray();
            }
        }
    }
}
