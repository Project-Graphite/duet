using System;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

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

        public static BitmapSource Thumbnail(BitmapSource image)
        {
            var scale = Math.Min(192.0 / image.PixelWidth, 128.0 / image.PixelHeight);
            var thumbnail = new TransformedBitmap(image, new ScaleTransform(scale, scale));
            thumbnail.Freeze();
            return thumbnail;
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

    sealed class CaptureToast : Window
    {
        const string Layout = @"
<Border x:Name='Card' Margin='20' Padding='12' CornerRadius='12' BorderThickness='1' Background='{DynamicResource SurfaceRaised}' BorderBrush='{DynamicResource Outline}'>
  <Border.Effect><DropShadowEffect BlurRadius='24' ShadowDepth='4' Opacity='0.35'/></Border.Effect>
  <DockPanel>
    <Border x:Name='ThumbFrame' DockPanel.Dock='Left' Width='96' Height='64' CornerRadius='8' ClipToBounds='True' Margin='0,0,12,0' Background='{DynamicResource Surface}'>
      <Image x:Name='Thumb' Stretch='UniformToFill'/>
    </Border>
    <StackPanel VerticalAlignment='Center'>
      <TextBlock x:Name='Headline' Style='{DynamicResource BodyStrong}' AutomationProperties.LiveSetting='Polite'/>
      <TextBlock x:Name='Detail' Style='{DynamicResource Muted}' TextWrapping='NoWrap' TextTrimming='CharacterEllipsis' MaxWidth='260'/>
      <StackPanel Orientation='Horizontal' Margin='0,10,0,0'>
        <Button x:Name='OpenButton' Style='{DynamicResource AccentButton}' Content='Open'/>
        <Button x:Name='FolderButton' Style='{DynamicResource Button}' Margin='8,0,0,0' Content='Show in folder'/>
      </StackPanel>
    </StackPanel>
  </DockPanel>
</Border>";

        static readonly TimeSpan Visible = TimeSpan.FromSeconds(7);
        static readonly TimeSpan Lingering = TimeSpan.FromSeconds(3);
        static CaptureToast current;

        readonly FrameworkElement root;
        readonly TranslateTransform slide = new TranslateTransform();
        readonly DispatcherTimer dismissal = new DispatcherTimer();
        bool leaving;

        public static void Show(BitmapSource thumbnail, string headline, string detail, string path)
        {
            current?.Close();
            current = new CaptureToast(thumbnail, headline, detail, path);
            current.Show();
        }

        CaptureToast(BitmapSource thumbnail, string headline, string detail, string path)
        {
            Resources.MergedDictionaries.Add(Design.Shared);
            root = Design.Parse(Layout);
            root.LayoutTransform = Design.Zoom;
            Content = root;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            ShowActivated = false;
            Topmost = true;
            ResizeMode = ResizeMode.NoResize;
            SizeToContent = SizeToContent.WidthAndHeight;
            Title = "Duet";
            var card = (FrameworkElement)root.FindName("Card");
            card.RenderTransform = slide;
            ((Image)root.FindName("Thumb")).Source = thumbnail;
            ((UIElement)root.FindName("ThumbFrame")).Visibility = thumbnail == null ? Visibility.Collapsed : Visibility.Visible;
            ((TextBlock)root.FindName("Headline")).Text = headline;
            ((TextBlock)root.FindName("Detail")).Text = detail;
            var open = (Button)root.FindName("OpenButton");
            var folder = (Button)root.FindName("FolderButton");
            AutomationProperties.SetName(open, "Open " + Path.GetFileName(path));
            AutomationProperties.SetName(folder, "Show " + Path.GetFileName(path) + " in its folder");
            open.Click += (s, e) =>
            {
                Process.Start(new ProcessStartInfo(path) { UseShellExecute = true })?.Dispose();
                Leave();
            };
            folder.Click += (s, e) =>
            {
                Process.Start("explorer.exe", "/select,\"" + path + "\"")?.Dispose();
                Leave();
            };
            dismissal.Interval = Visible;
            dismissal.Tick += (s, e) => Leave();
            root.MouseEnter += (s, e) => dismissal.Stop();
            root.MouseLeave += (s, e) =>
            {
                dismissal.Interval = Lingering;
                dismissal.Start();
            };
            SizeChanged += (s, e) =>
            {
                var area = SystemParameters.WorkArea;
                Left = area.Right - ActualWidth;
                Top = area.Bottom - ActualHeight;
            };
            ContentRendered += (s, e) =>
            {
                Glide(24, 0, 0, 1);
                dismissal.Start();
            };
            Closed += (s, e) =>
            {
                dismissal.Stop();
                if (current == this) current = null;
            };
        }

        void Glide(double fromOffset, double toOffset, double fromOpacity, double toOpacity, Action done = null)
        {
            if (!SystemParameters.ClientAreaAnimation)
            {
                done?.Invoke();
                return;
            }
            var spline = new KeySpline(DesignTokens.Motion.Easing[0], DesignTokens.Motion.Easing[1], DesignTokens.Motion.Easing[2], DesignTokens.Motion.Easing[3]);
            Func<double, double, DoubleAnimationUsingKeyFrames> tween = (from, to) => new DoubleAnimationUsingKeyFrames
            {
                Duration = TimeSpan.FromMilliseconds(DesignTokens.Motion.Normal),
                KeyFrames = { new DiscreteDoubleKeyFrame(from, KeyTime.FromPercent(0)), new SplineDoubleKeyFrame(to, KeyTime.FromPercent(1), spline) }
            };
            var fade = tween(fromOpacity, toOpacity);
            if (done != null) fade.Completed += (s, e) => done();
            slide.BeginAnimation(TranslateTransform.YProperty, tween(fromOffset, toOffset));
            root.BeginAnimation(OpacityProperty, fade);
        }

        void Leave()
        {
            if (leaving) return;
            leaving = true;
            dismissal.Stop();
            Glide(0, 24, 1, 0, Close);
        }
    }
}
