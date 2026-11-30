using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Duet
{
    sealed class PreviewPicture : Grid
    {
        readonly Image image;
        readonly ScaleTransform scale = new ScaleTransform(1, 1);
        readonly TranslateTransform pan = new TranslateTransform();
        Point origin;

        public PreviewPicture(ImageSource source, Action zoomed)
        {
            ClipToBounds = true;
            Background = Brushes.Transparent;
            var transform = new TransformGroup();
            transform.Children.Add(scale);
            transform.Children.Add(pan);
            image = new Image { Source = source, RenderTransform = transform, RenderTransformOrigin = new Point(.5, .5) };
            Children.Add(image);
            MouseWheel += (s, e) =>
            {
                Zoom(scale.ScaleX * Math.Pow(1.25, e.Delta / 120.0), zoomed);
                e.Handled = true;
            };
            MouseLeftButtonDown += (s, e) =>
            {
                if (e.ClickCount == 2) Zoom(scale.ScaleX > 1 ? 1 : 2, zoomed);
                if (scale.ScaleX > 1)
                {
                    origin = e.GetPosition(this);
                    CaptureMouse();
                }
            };
            MouseMove += (s, e) =>
            {
                if (!IsMouseCaptured || e.LeftButton != MouseButtonState.Pressed) return;
                var position = e.GetPosition(this);
                var delta = position - origin;
                origin = position;
                pan.X += delta.X;
                pan.Y += delta.Y;
                LimitPan();
            };
            MouseLeftButtonUp += (s, e) => ReleaseMouseCapture();
            SizeChanged += (s, e) => LimitPan();
        }

        public ImageSource Source
        {
            set
            {
                image.Source = value;
                LimitPan();
            }
        }

        void Zoom(double value, Action zoomed)
        {
            scale.ScaleX = scale.ScaleY = Math.Max(1, Math.Min(8, value));
            LimitPan();
            if (scale.ScaleX > 1) zoomed();
        }

        void LimitPan()
        {
            var fit = Math.Min(ActualWidth / image.Source.Width, ActualHeight / image.Source.Height);
            var x = Math.Max(0, (image.Source.Width * fit * scale.ScaleX - ActualWidth) / 2);
            var y = Math.Max(0, (image.Source.Height * fit * scale.ScaleY - ActualHeight) / 2);
            pan.X = Math.Max(-x, Math.Min(x, pan.X));
            pan.Y = Math.Max(-y, Math.Min(y, pan.Y));
        }
    }
}
