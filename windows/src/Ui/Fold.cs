using System;
using System.Windows;
using System.Windows.Controls;

namespace Duet
{
    public sealed class Fold : Decorator
    {
        public static readonly DependencyProperty OpennessProperty = DependencyProperty.Register("Openness", typeof(double), typeof(Fold), new FrameworkPropertyMetadata(1.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

        public bool IsOpen { get; private set; } = true;

        double Openness => (double)GetValue(OpennessProperty);

        public void Toggle(bool open, Action done = null)
        {
            if (IsOpen == open) return;
            IsOpen = open;
            if (open) Visibility = Visibility.Visible;
            Design.Glide(this, OpennessProperty, open ? 1 : 0, IsLoaded, () =>
            {
                if (IsOpen != open) return;
                if (!open) Visibility = Visibility.Collapsed;
                done?.Invoke();
            });
        }

        public void Unroll()
        {
            BeginAnimation(OpennessProperty, null);
            SetValue(OpennessProperty, 0.0);
            Design.Glide(this, OpennessProperty, 1, true, null);
        }

        protected override Size MeasureOverride(Size available)
        {
            Child.Measure(new Size(available.Width, double.PositiveInfinity));
            ClipToBounds = Openness < 1;
            return new Size(Child.DesiredSize.Width, Child.DesiredSize.Height * Openness);
        }

        protected override Size ArrangeOverride(Size final)
        {
            Child.Arrange(new Rect(0, 0, final.Width, Child.DesiredSize.Height));
            return final;
        }
    }
}
