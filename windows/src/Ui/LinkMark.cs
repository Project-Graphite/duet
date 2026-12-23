using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Duet
{
    public sealed class LinkMark : Viewbox
    {
        const double Drift = 5;

        readonly TranslateTransform phone = new TranslateTransform(-Drift, 0);
        readonly TranslateTransform pc = new TranslateTransform(Drift, 0);
        bool linked;

        public LinkMark()
        {
            Child = new Canvas
            {
                Width = 68,
                Height = 38,
                Children =
                {
                    Half("M62.438,54 L54,68.614 L37.125,68.614 L28.688,54 L37.125,39.386 L54,39.386 Z", "TextMuted", phone),
                    Half("M79.313,54 L70.875,68.614 L54,68.614 L45.563,54 L54,39.386 L70.875,39.386 Z", "Text", pc)
                }
            };
        }

        static Path Half(string outline, string ink, TranslateTransform shift)
        {
            var half = new Path { Data = Geometry.Parse(outline), StrokeThickness = 6.75, StrokeLineJoin = PenLineJoin.Round, RenderTransform = shift };
            half.SetResourceReference(Shape.StrokeProperty, ink);
            Canvas.SetLeft(half, -20);
            Canvas.SetTop(half, -35);
            return half;
        }

        public void Show(bool nowLinked, bool searching)
        {
            Design.Breathe(this, searching);
            if (linked == nowLinked) return;
            linked = nowLinked;
            Design.Glide(phone, TranslateTransform.XProperty, linked ? 0 : -Drift, IsLoaded);
            Design.Glide(pc, TranslateTransform.XProperty, linked ? 0 : Drift, IsLoaded);
        }
    }
}
