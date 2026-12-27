using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Microsoft.Win32;

namespace Duet
{
    public static class Design
    {
        public static readonly DependencyProperty GlyphProperty = DependencyProperty.RegisterAttached("Glyph", typeof(Geometry), typeof(Design), new FrameworkPropertyMetadata(null));

        public static Geometry GetGlyph(DependencyObject element) => (Geometry)element.GetValue(GlyphProperty);

        public static void SetGlyph(DependencyObject element, Geometry value) => element.SetValue(GlyphProperty, value);

        public static readonly DependencyProperty BadgeProperty = DependencyProperty.RegisterAttached("Badge", typeof(string), typeof(Design), new FrameworkPropertyMetadata(null, (element, change) =>
        {
            if (change.NewValue != null && (element as Control)?.Template?.FindName("count", (Control)element) is UIElement count && ((Control)element).IsLoaded) Pop(count);
        }));

        public static string GetBadge(DependencyObject element) => (string)element.GetValue(BadgeProperty);

        public static void SetBadge(DependencyObject element, string value) => element.SetValue(BadgeProperty, value);

        public static readonly DependencyProperty SlidesProperty = DependencyProperty.RegisterAttached("Slides", typeof(bool), typeof(Design), new FrameworkPropertyMetadata(false, (element, change) =>
        {
            if ((bool)change.NewValue) ((Border)element).SizeChanged += Slide;
        }));

        public static bool GetSlides(DependencyObject element) => (bool)element.GetValue(SlidesProperty);

        public static void SetSlides(DependencyObject element, bool value) => element.SetValue(SlidesProperty, value);

        public static readonly DependencyProperty EasesProperty = DependencyProperty.RegisterAttached("Eases", typeof(bool), typeof(Design), new FrameworkPropertyMetadata(false, (element, change) =>
        {
            var bar = (ProgressBar)element;
            bar.Loaded += (s, e) => Fill(bar, false);
            bar.ValueChanged += (s, e) => Fill(bar, bar.IsLoaded);
        }));

        public static bool GetEases(DependencyObject element) => (bool)element.GetValue(EasesProperty);

        public static void SetEases(DependencyObject element, bool value) => element.SetValue(EasesProperty, value);

        public static readonly DependencyProperty ArrivesProperty = DependencyProperty.RegisterAttached("Arrives", typeof(bool), typeof(Design), new FrameworkPropertyMetadata(false, (element, change) =>
        {
            if ((bool)change.NewValue) ((FrameworkElement)element).Loaded += (s, e) => Arrive((UIElement)s);
        }));

        public static bool GetArrives(DependencyObject element) => (bool)element.GetValue(ArrivesProperty);

        public static void SetArrives(DependencyObject element, bool value) => element.SetValue(ArrivesProperty, value);

        static readonly DependencyProperty BreathingProperty = DependencyProperty.RegisterAttached("Breathing", typeof(bool), typeof(Design), new FrameworkPropertyMetadata(false));

        public static object Tip(string label, string shortcut)
        {
            if (shortcut == null) return label;
            var keys = new TextBlock { Text = shortcut, Margin = new Thickness(12, 0, 0, 0) };
            keys.SetResourceReference(TextBlock.ForegroundProperty, "TextMuted");
            return new StackPanel { Orientation = Orientation.Horizontal, Children = { new TextBlock { Text = label }, keys } };
        }

        public static readonly int[] InterfaceSizes = { 90, 100, 110, 125, 150 };

        public static readonly ScaleTransform Zoom = new ScaleTransform(1, 1);

        public static int InterfaceSize { get; private set; } = 100;

        public static event Action InterfaceSizeChanged;

        public static void UseInterfaceSize(int percent)
        {
            InterfaceSize = InterfaceSizes.Contains(percent) ? percent : 100;
            Zoom.ScaleX = Zoom.ScaleY = InterfaceSize / 100.0;
            InterfaceSizeChanged?.Invoke();
        }

        static readonly KeySpline Curve = Frozen(new KeySpline(DesignTokens.Motion.Easing[0], DesignTokens.Motion.Easing[1], DesignTokens.Motion.Easing[2], DesignTokens.Motion.Easing[3]));

        static readonly Dictionary<Tuple<double, double, int, int>, DoubleAnimationUsingKeyFrames> Tweens = new Dictionary<Tuple<double, double, int, int>, DoubleAnimationUsingKeyFrames>();

        static readonly DoubleAnimation Pulse = Frozen(new DoubleAnimation(1, 0.45, TimeSpan.FromMilliseconds(900)) { AutoReverse = true, RepeatBehavior = new RepeatBehavior(3), EasingFunction = new SineEase() });

        const double Lift = 8;
        const double Squeezed = 0.97;
        const int Stagger = 35;
        const int Staggered = 8;

        static T Frozen<T>(T freezable) where T : Freezable
        {
            freezable.Freeze();
            return freezable;
        }

        static readonly string Namespaces = "xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' xmlns:duet='clr-namespace:Duet;assembly=" + typeof(Design).Assembly.GetName().Name + "'";

        public static readonly ResourceDictionary Shared = Build();

        public static bool Dark { get; private set; }

        public static event Action ThemeChanged;

        static string Weight(int weight) => weight >= 700 ? "Bold" : weight >= 600 ? "SemiBold" : weight >= 500 ? "Medium" : "Normal";

        static string Number(double value) => value.ToString(CultureInfo.InvariantCulture);

        public static bool Animates => SystemParameters.ClientAreaAnimation;

        static DoubleAnimationUsingKeyFrames Tween(double from, double to, int milliseconds, int delay = 0)
        {
            var key = Tuple.Create(from, to, milliseconds, delay);
            if (Tweens.TryGetValue(key, out var found)) return found;
            var tween = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromMilliseconds(delay + milliseconds), FillBehavior = FillBehavior.Stop };
            tween.KeyFrames.Add(new DiscreteDoubleKeyFrame(from, KeyTime.FromTimeSpan(TimeSpan.Zero)));
            if (delay > 0) tween.KeyFrames.Add(new DiscreteDoubleKeyFrame(from, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(delay))));
            tween.KeyFrames.Add(new SplineDoubleKeyFrame(to, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(delay + milliseconds)), Curve));
            return Tweens[key] = Frozen(tween);
        }

        static string Span(int milliseconds) => TimeSpan.FromMilliseconds(milliseconds).ToString("c", CultureInfo.InvariantCulture);

        static string Tween(string target, string property, double from, double to, int milliseconds, string fill = "Stop") => "<BeginStoryboard><Storyboard><DoubleAnimationUsingKeyFrames" + (target == null ? "" : " Storyboard.TargetName='" + target + "'") + " Storyboard.TargetProperty='" + property
            + "' FillBehavior='" + fill + "' Duration='" + Span(milliseconds) + "'><DiscreteDoubleKeyFrame KeyTime='0%' Value='" + Number(from)
            + "'/><SplineDoubleKeyFrame KeyTime='100%' KeySpline='" + string.Join(",", DesignTokens.Motion.Easing.Select(Number)) + "' Value='" + Number(to) + "'/></DoubleAnimationUsingKeyFrames></Storyboard></BeginStoryboard>";

        static string Transition(string trigger, string target, string property, double rest, double active, int milliseconds = DesignTokens.Motion.Fast, string fill = "Stop") => Transition(trigger, milliseconds, fill, Tuple.Create(target, property, rest, active));

        static string Transition(string trigger, int milliseconds, string fill, params Tuple<string, string, double, double>[] moves) => !Animates ? "" :
            "<" + trigger + ".EnterActions>" + string.Concat(moves.Select(move => Tween(move.Item1, move.Item2, move.Item3, move.Item4, milliseconds, fill))) + "</" + trigger + ".EnterActions><" + trigger + ".ExitActions>"
            + string.Concat(moves.Select(move => Tween(move.Item1, move.Item2, move.Item4, move.Item3, milliseconds, fill))) + "</" + trigger + ".ExitActions>";

        static string FieldStyle(string key, string type, string hint = "", string hinted = "") => @"
    <Style x:Key='" + key + @"' TargetType='" + type + @"'>
      <Setter Property='Foreground' Value='{DynamicResource Text}'/><Setter Property='CaretBrush' Value='{DynamicResource Text}'/><Setter Property='SelectionBrush' Value='{DynamicResource Accent}'/>
      <Setter Property='FontSize' Value='14'/><Setter Property='MinHeight' Value='38'/><Setter Property='FocusVisualStyle' Value='{x:Null}'/>
      <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='" + type + @"'>
        <Border x:Name='b' Background='{DynamicResource SurfaceRaised}' BorderBrush='Transparent' BorderThickness='1.5' CornerRadius='" + Number(DesignTokens.Radius.S) + @"' Padding='10,7'>
          <Grid>
            <Border x:Name='ring' Margin='-11.5,-8.5' BorderBrush='{DynamicResource Accent}' BorderThickness='1.5' CornerRadius='" + Number(DesignTokens.Radius.S) + @"' Opacity='0' IsHitTestVisible='False'/>
            " + hint + @"
            <ScrollViewer x:Name='PART_ContentHost' Focusable='False' VerticalScrollBarVisibility='Hidden' HorizontalScrollBarVisibility='Hidden'/>
          </Grid>
        </Border>
        <ControlTemplate.Triggers>
          " + hinted + @"
          <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='b' Property='BorderBrush' Value='{DynamicResource Outline}'/></Trigger>
          <Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='ring' Property='Opacity' Value='1'/>" + Transition("Trigger", "ring", "Opacity", 0, 1) + @"</Trigger>
          <Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='0.45'/></Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate></Setter.Value></Setter>
    </Style>";

        static string Hover(string target = "h", string setters = "") => "<Trigger Property='IsMouseOver' Value='True'><Setter TargetName='" + target + "' Property='Opacity' Value='1'/>" + setters + Transition("Trigger", target, "Opacity", 0, 1) + "</Trigger>";

        static string Press(string target = "r", bool squeeze = false) => "<Trigger Property='IsPressed' Value='True'><Setter TargetName='" + target + "' Property='Opacity' Value='0.75'/>"
            + (squeeze ? Transition("Trigger", DesignTokens.Motion.Fast, "Stop", Tuple.Create(target, "Opacity", 1.0, 0.75), Tuple.Create("press", "ScaleX", 1.0, Squeezed), Tuple.Create("press", "ScaleY", 1.0, Squeezed)) : Transition("Trigger", target, "Opacity", 1, 0.75)) + "</Trigger>";

        static string Turn() => !Animates ? "<Trigger Property='IsChecked' Value='True'><Setter TargetName='chevron' Property='RenderTransform'><Setter.Value><RotateTransform Angle='180'/></Setter.Value></Setter></Trigger>"
            : "<Trigger Property='IsChecked' Value='True'>" + Transition("Trigger", "turn", "Angle", 0, 180, DesignTokens.Motion.Normal, "HoldEnd") + "</Trigger>";

        static string Shimmer() => !Animates ? "" : "<Style.Triggers><Trigger Property='IsVisible' Value='True'><Trigger.EnterActions><BeginStoryboard x:Name='shimmer'><Storyboard><DoubleAnimation Storyboard.TargetProperty='Opacity' From='1' To='0.45' Duration='0:0:0.9' AutoReverse='True' RepeatBehavior='8x'><DoubleAnimation.EasingFunction><SineEase/></DoubleAnimation.EasingFunction></DoubleAnimation></Storyboard></BeginStoryboard></Trigger.EnterActions><Trigger.ExitActions><StopStoryboard BeginStoryboardName='shimmer'/></Trigger.ExitActions></Trigger></Style.Triggers>";


        static string Appear() => !Animates ? "" : "<EventTrigger RoutedEvent='FrameworkElement.Loaded'>" + Tween(null, "Opacity", 0, 1, DesignTokens.Motion.Fast) + "</EventTrigger>";

        static string Unfold() => !Animates ? "" :
            "<Trigger.EnterActions>" + Tween("squash", "ScaleY", 0.001, 1, DesignTokens.Motion.Normal) + Tween("body", "Opacity", 0, 1, DesignTokens.Motion.Normal) + "</Trigger.EnterActions><Trigger.ExitActions>" + Tween("squash", "ScaleY", 1, 0.001, DesignTokens.Motion.Normal) + Tween("body", "Opacity", 1, 0, DesignTokens.Motion.Normal)
            + "<BeginStoryboard><Storyboard><ObjectAnimationUsingKeyFrames Storyboard.TargetName='body' Storyboard.TargetProperty='Visibility' FillBehavior='Stop' Duration='" + Span(DesignTokens.Motion.Normal)
            + "'><DiscreteObjectKeyFrame KeyTime='0%' Value='{x:Static Visibility.Visible}'/></ObjectAnimationUsingKeyFrames></Storyboard></BeginStoryboard></Trigger.ExitActions>";

        public static void Glide(IAnimatable target, DependencyProperty property, double to, bool animate, Action done = null)
        {
            if (animate && Animates)
            {
                var glide = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromMilliseconds(DesignTokens.Motion.Normal), KeyFrames = { new SplineDoubleKeyFrame(to, KeyTime.FromPercent(1), Curve) } };
                if (done != null) glide.Completed += (s, e) => done();
                target.BeginAnimation(property, glide);
            }
            else
            {
                target.BeginAnimation(property, null);
                ((DependencyObject)target).SetValue(property, to);
                done?.Invoke();
            }
        }

        static void Fill(ProgressBar bar, bool animate)
        {
            if (bar.Template?.FindName("fill", bar) is ScaleTransform fill) Glide(fill, ScaleTransform.ScaleXProperty, Math.Max(0.001, bar.Value), animate);
        }

        static void Slide(object sender, SizeChangedEventArgs e)
        {
            var group = (Border)sender;
            group.SizeChanged -= Slide;
            var items = (Panel)group.Child;
            var shift = new TranslateTransform();
            var stretch = new ScaleTransform();
            var thumb = new Border { CornerRadius = new CornerRadius(DesignTokens.Radius.S - 3), BorderThickness = new Thickness(1), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, IsHitTestVisible = false, RenderTransformOrigin = new Point(0, 0.5), RenderTransform = new TransformGroup { Children = { stretch, shift } } };
            thumb.SetResourceReference(Border.BackgroundProperty, "Background");
            thumb.SetResourceReference(Border.BorderBrushProperty, "OutlineStrong");
            var host = new Grid();
            group.Child = host;
            host.Children.Add(thumb);
            host.Children.Add(items);
            Action<bool> place = animate =>
            {
                var chosen = items.Children.OfType<RadioButton>().FirstOrDefault(radio => radio.IsChecked == true);
                thumb.Visibility = chosen == null || chosen.ActualWidth == 0 ? Visibility.Hidden : Visibility.Visible;
                if (thumb.Visibility == Visibility.Hidden) return;
                thumb.Width = items.Children.OfType<RadioButton>().Max(radio => radio.ActualWidth);
                thumb.Height = chosen.ActualHeight;
                var corner = chosen.TranslatePoint(new Point(), items);
                Glide(shift, TranslateTransform.XProperty, corner.X, animate);
                Glide(shift, TranslateTransform.YProperty, corner.Y, animate);
                Glide(stretch, ScaleTransform.ScaleXProperty, chosen.ActualWidth / thumb.Width, animate);
            };
            host.AddHandler(ToggleButton.CheckedEvent, new RoutedEventHandler((s, a) => place(true)));
            host.SizeChanged += (s, a) => place(false);
        }

        public static void Enter(UIElement element)
        {
            if (!Animates) return;
            element.BeginAnimation(UIElement.OpacityProperty, Tween(0, 1, DesignTokens.Motion.Normal));
        }

        public static void Pop(UIElement element)
        {
            if (!Animates) return;
            var grow = new ScaleTransform();
            element.RenderTransform = grow;
            element.RenderTransformOrigin = new Point(0.5, 0);
            grow.BeginAnimation(ScaleTransform.ScaleXProperty, Tween(0.96, 1, DesignTokens.Motion.Normal));
            grow.BeginAnimation(ScaleTransform.ScaleYProperty, Tween(0.96, 1, DesignTokens.Motion.Normal));
        }

        public static void Settle(UIElement element)
        {
            if (Animates) element.BeginAnimation(UIElement.OpacityProperty, Tween(0.4, 1, DesignTokens.Motion.Fast));
        }

        public static void Rise(UIElement element, int delay = 0)
        {
            if (!Animates) return;
            element.BeginAnimation(UIElement.OpacityProperty, Tween(0, 1, DesignTokens.Motion.Normal, delay));
            if (element.RenderTransform != Transform.Identity && !(element.RenderTransform is TranslateTransform)) return;
            var shift = element.RenderTransform as TranslateTransform;
            if (shift == null || shift.IsFrozen) element.RenderTransform = shift = new TranslateTransform();
            shift.BeginAnimation(TranslateTransform.YProperty, Tween(Lift, 0, DesignTokens.Motion.Normal, delay));
        }

        public static void Cascade(IEnumerable<UIElement> elements)
        {
            var index = 0;
            foreach (var element in elements.Where(element => element.Visibility == Visibility.Visible).Take(Staggered)) Rise(element, index++ * Stagger);
        }

        public static void Arrive(UIElement element)
        {
            var siblings = VisualTreeHelper.GetParent(element) is Panel panel ? panel.Children.Cast<UIElement>().TakeWhile(sibling => sibling != element).Count(sibling => sibling.Visibility == Visibility.Visible) : 0;
            Rise(element, siblings < Staggered ? siblings * Stagger : 0);
        }

        public static void Reveal(UIElement element, bool visible)
        {
            var hidden = element.Visibility != Visibility.Visible;
            element.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
            if (visible && hidden && element is FrameworkElement shown && shown.IsLoaded) Rise(element);
        }

        public static void Leave(UIElement element, Action done)
        {
            if (!Animates)
            {
                done();
                return;
            }
            var fade = Tween(1, 0, DesignTokens.Motion.Fast).Clone();
            fade.FillBehavior = FillBehavior.HoldEnd;
            fade.Completed += (s, e) => done();
            element.BeginAnimation(UIElement.OpacityProperty, fade);
        }


        public static void Breathe(UIElement element, bool on)
        {
            if ((bool)element.GetValue(BreathingProperty) == on) return;
            element.SetValue(BreathingProperty, on);
            element.BeginAnimation(UIElement.OpacityProperty, on && Animates ? Pulse : null);
        }


        static string Type(string key, double size, double line, int weight, string font = "{x:Null}") => @"
    <Style x:Key='" + key + @"' TargetType='TextBlock'>
      <Setter Property='FontSize' Value='" + Number(size) + @"'/><Setter Property='LineHeight' Value='" + Number(line) + @"'/><Setter Property='FontWeight' Value='" + Weight(weight) + @"'/>
      <Setter Property='TextWrapping' Value='Wrap'/><Setter Property='Foreground' Value='{DynamicResource Text}'/>" + (font == "{x:Null}" ? "" : "<Setter Property='FontFamily' Value='" + font + "'/>") + @"
    </Style>";

        static string ButtonTemplate(string hover) => @"<ControlTemplate TargetType='ButtonBase'>
        <Grid x:Name='r' RenderTransformOrigin='0.5,0.5'><Grid.RenderTransform><ScaleTransform x:Name='press'/></Grid.RenderTransform>
          <Border Background='{TemplateBinding Background}' CornerRadius='" + Number(DesignTokens.Radius.S) + @"'/>
          <Border x:Name='h' Background='{DynamicResource " + hover + @"}' CornerRadius='" + Number(DesignTokens.Radius.S) + @"' Opacity='0' IsHitTestVisible='False'/>
          <Border BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='{TemplateBinding BorderThickness}' CornerRadius='" + Number(DesignTokens.Radius.S) + @"' Padding='{TemplateBinding Padding}'>
            <StackPanel Orientation='Horizontal' HorizontalAlignment='Center' VerticalAlignment='Center'>
              <Path x:Name='glyph' Data='{Binding (duet:Design.Glyph), RelativeSource={RelativeSource TemplatedParent}}' Style='{StaticResource Icon}' Stroke='{TemplateBinding Foreground}' Margin='0,0,8,0'/>
              <ContentPresenter VerticalAlignment='Center' TextElement.FontSize='14' TextElement.FontWeight='Medium'/>
            </StackPanel>
          </Border>
        </Grid>
        <ControlTemplate.Triggers>"
            + Hover() + Press("r", true) + @"
          <Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='0.45'/></Trigger>
          <Trigger Property='duet:Design.Glyph' Value='{x:Null}'><Setter TargetName='glyph' Property='Visibility' Value='Collapsed'/></Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate>";

        static string Styles => @"
<ResourceDictionary " + Namespaces + @">
    <Style x:Key='FocusRing'>
      <Setter Property='Control.Template'><Setter.Value><ControlTemplate>
        <Rectangle Margin='-3' RadiusX='10' RadiusY='10' Stroke='{DynamicResource Accent}' StrokeThickness='2'/>
      </ControlTemplate></Setter.Value></Setter>
    </Style>"
            + Type("Display", DesignTokens.TypeScale.Display.Size, DesignTokens.TypeScale.Display.Line, DesignTokens.TypeScale.Display.Weight)
            + Type("Title", DesignTokens.TypeScale.Title.Size, DesignTokens.TypeScale.Title.Line, DesignTokens.TypeScale.Title.Weight)
            + Type("Headline", DesignTokens.TypeScale.Headline.Size, DesignTokens.TypeScale.Headline.Line, DesignTokens.TypeScale.Headline.Weight)
            + Type("Body", DesignTokens.TypeScale.Body.Size, DesignTokens.TypeScale.Body.Line, DesignTokens.TypeScale.Body.Weight)
            + Type("BodyStrong", DesignTokens.TypeScale.BodyStrong.Size, DesignTokens.TypeScale.BodyStrong.Line, DesignTokens.TypeScale.BodyStrong.Weight)
            + Type("Caption", DesignTokens.TypeScale.Caption.Size, DesignTokens.TypeScale.Caption.Line, DesignTokens.TypeScale.Caption.Weight)
            + Type("Mono", DesignTokens.TypeScale.Mono.Size, DesignTokens.TypeScale.Mono.Line, DesignTokens.TypeScale.Mono.Weight, "Cascadia Mono, Consolas") + @"
    <Style x:Key='Muted' TargetType='TextBlock' BasedOn='{StaticResource Caption}'><Setter Property='Foreground' Value='{DynamicResource TextMuted}'/><Setter Property='FontSize' Value='13'/><Setter Property='LineHeight' Value='19'/></Style>
    <Style x:Key='Lead' TargetType='TextBlock' BasedOn='{StaticResource Body}'><Setter Property='Foreground' Value='{DynamicResource TextMuted}'/><Setter Property='Margin' Value='0,0,0," + Number(DesignTokens.Space.Xl) + @"'/></Style>
    <Style x:Key='Section' TargetType='TextBlock' BasedOn='{StaticResource Muted}'><Setter Property='FontWeight' Value='SemiBold'/><Setter Property='Margin' Value='20,20,0,8'/></Style>
    <Style x:Key='Panel' TargetType='Border'>
      <Setter Property='Background' Value='{DynamicResource Surface}'/><Setter Property='CornerRadius' Value='" + Number(DesignTokens.Radius.L) + @"'/>
      <Setter Property='Padding' Value='" + Number(DesignTokens.Space.L + 4) + @"'/><Setter Property='Margin' Value='0,0,0," + Number(DesignTokens.Space.M) + @"'/>
    </Style>
    <Style x:Key='Callout' TargetType='Border'>
      <Setter Property='Background' Value='{DynamicResource WarningSoft}'/><Setter Property='BorderBrush' Value='{DynamicResource WarningLine}'/><Setter Property='BorderThickness' Value='1'/>
      <Setter Property='CornerRadius' Value='" + Number(DesignTokens.Radius.L) + @"'/><Setter Property='Padding' Value='" + Number(DesignTokens.Space.L) + @"'/><Setter Property='Margin' Value='0,0,0," + Number(DesignTokens.Space.M) + @"'/>
    </Style>
    <Style x:Key='Pill' TargetType='ContentControl'>
      <Setter Property='Foreground' Value='{DynamicResource TextMuted}'/><Setter Property='Focusable' Value='False'/><Setter Property='HorizontalAlignment' Value='Left'/><Setter Property='VerticalAlignment' Value='Center'/>
      <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ContentControl'>
        <DockPanel>
          <Ellipse DockPanel.Dock='Left' Width='6' Height='6' Margin='0,1,8,0' VerticalAlignment='Center' Fill='{TemplateBinding Foreground}'/>
          <ContentPresenter VerticalAlignment='Center' TextElement.FontSize='13' TextElement.FontWeight='Medium' TextElement.Foreground='{TemplateBinding Foreground}'><ContentPresenter.Resources><Style TargetType='TextBlock'><Setter Property='TextTrimming' Value='CharacterEllipsis'/></Style></ContentPresenter.Resources></ContentPresenter>
        </DockPanel>
      </ControlTemplate></Setter.Value></Setter>
    </Style>
    <Style x:Key='Icon' TargetType='Path'>
      <Setter Property='Width' Value='24'/><Setter Property='Height' Value='24'/><Setter Property='Stretch' Value='None'/>
      <Setter Property='StrokeThickness' Value='" + Number(DesignIcons.Stroke) + @"'/><Setter Property='StrokeStartLineCap' Value='Round'/><Setter Property='StrokeEndLineCap' Value='Round'/><Setter Property='StrokeLineJoin' Value='Round'/>
      <Setter Property='Stroke' Value='{DynamicResource TextMuted}'/><Setter Property='SnapsToDevicePixels' Value='True'/>
    </Style>
    <Style x:Key='ButtonBase' TargetType='ButtonBase'>
      <Setter Property='Foreground' Value='{DynamicResource Text}'/><Setter Property='Background' Value='{DynamicResource SurfaceRaised}'/><Setter Property='Cursor' Value='Hand'/>
      <Setter Property='FocusVisualStyle' Value='{StaticResource FocusRing}'/><Setter Property='MinHeight' Value='36'/><Setter Property='HorizontalAlignment' Value='Left'/><Setter Property='Padding' Value='16,7'/><Setter Property='BorderThickness' Value='0'/>
      <Setter Property='Template'><Setter.Value>" + ButtonTemplate("SurfaceOverlay") + @"</Setter.Value></Setter>
    </Style>
    <Style x:Key='Button' TargetType='Button' BasedOn='{StaticResource ButtonBase}'/>
    <Style x:Key='AccentButton' TargetType='Button' BasedOn='{StaticResource ButtonBase}'>
      <Setter Property='Background' Value='Transparent'/><Setter Property='Foreground' Value='{DynamicResource Text}'/><Setter Property='BorderBrush' Value='{DynamicResource Accent}'/><Setter Property='BorderThickness' Value='1.5'/><Setter Property='Padding' Value='15,6'/>
    </Style>
    <Style x:Key='SubtleButton' TargetType='Button' BasedOn='{StaticResource ButtonBase}'>
      <Setter Property='Background' Value='Transparent'/><Setter Property='Foreground' Value='{DynamicResource TextMuted}'/><Setter Property='Padding' Value='12,7'/>
    </Style>
    <Style x:Key='DangerButton' TargetType='Button' BasedOn='{StaticResource ButtonBase}'>
      <Setter Property='Background' Value='{DynamicResource DangerSoft}'/><Setter Property='Foreground' Value='{DynamicResource Danger}'/>
      <Setter Property='Template'><Setter.Value>" + ButtonTemplate("DangerSoft") + @"</Setter.Value></Setter>
    </Style>
    <Style x:Key='DangerOutline' TargetType='Button' BasedOn='{StaticResource AccentButton}'><Setter Property='Foreground' Value='{DynamicResource Danger}'/><Setter Property='BorderBrush' Value='{DynamicResource Danger}'/></Style>
    <Style x:Key='IconButton' TargetType='ButtonBase'>
      <Setter Property='Foreground' Value='{DynamicResource TextMuted}'/><Setter Property='Cursor' Value='Hand'/><Setter Property='FocusVisualStyle' Value='{StaticResource FocusRing}'/>
      <Setter Property='Width' Value='36'/><Setter Property='Height' Value='36'/><Setter Property='VerticalAlignment' Value='Center'/><Setter Property='Background' Value='Transparent'/>
      <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ButtonBase'>
        <Grid x:Name='r' Background='Transparent' RenderTransformOrigin='0.5,0.5'><Grid.RenderTransform><ScaleTransform x:Name='press'/></Grid.RenderTransform>
          <Border Background='{TemplateBinding Background}' CornerRadius='" + Number(DesignTokens.Radius.S) + @"'/>
          <Border x:Name='h' Background='{DynamicResource SurfaceOverlay}' CornerRadius='" + Number(DesignTokens.Radius.S) + @"' Opacity='0' IsHitTestVisible='False'/>
          <Border x:Name='sel' Background='{DynamicResource SurfaceOverlay}' CornerRadius='" + Number(DesignTokens.Radius.S) + @"' Opacity='0' IsHitTestVisible='False'/>
          <Path Data='{Binding (duet:Design.Glyph), RelativeSource={RelativeSource TemplatedParent}}' Style='{StaticResource Icon}' Stroke='{TemplateBinding Foreground}' HorizontalAlignment='Center' VerticalAlignment='Center'/>
        </Grid>
        <ControlTemplate.Triggers>"
            + Hover("h", "<Setter Property='Foreground' Value='{DynamicResource Text}'/>") + Press("r", true) + @"
          <Trigger Property='ToggleButton.IsChecked' Value='True'><Setter TargetName='sel' Property='Opacity' Value='1'/><Setter Property='Foreground' Value='{DynamicResource Text}'/>" + Transition("Trigger", "sel", "Opacity", 0, 1) + @"</Trigger>
          <Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='0.45'/></Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate></Setter.Value></Setter>
    </Style>
    <Style x:Key='IconTile' TargetType='ToggleButton' BasedOn='{StaticResource IconButton}'><Setter Property='Background' Value='{DynamicResource SurfaceRaised}'/></Style>
    <Style x:Key='IconAccent' TargetType='Button' BasedOn='{StaticResource IconButton}'><Setter Property='Background' Value='{DynamicResource Accent}'/><Setter Property='Foreground' Value='{DynamicResource OnAccent}'/></Style>
    <Style x:Key='Chip' TargetType='ButtonBase'>
      <Setter Property='Foreground' Value='{DynamicResource Text}'/><Setter Property='Cursor' Value='Hand'/><Setter Property='FocusVisualStyle' Value='{StaticResource FocusRing}'/><Setter Property='Margin' Value='0,0,8,8'/>
      <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ButtonBase'>
        <Grid x:Name='r' RenderTransformOrigin='0.5,0.5'><Grid.RenderTransform><ScaleTransform x:Name='press'/></Grid.RenderTransform>
          <Border Background='{DynamicResource SurfaceRaised}' BorderBrush='{DynamicResource OutlineStrong}' BorderThickness='1' CornerRadius='" + Number(DesignTokens.Radius.S) + @"'/>
          <Border x:Name='h' Background='{DynamicResource SurfaceOverlay}' CornerRadius='" + Number(DesignTokens.Radius.S) + @"' Opacity='0' IsHitTestVisible='False'/>
          <StackPanel Orientation='Horizontal' HorizontalAlignment='Center' Margin='10,6,14,6'>
            <Path x:Name='glyph' Data='{Binding (duet:Design.Glyph), RelativeSource={RelativeSource TemplatedParent}}' Style='{StaticResource Icon}' Margin='0,0,6,0'/>
            <ContentPresenter VerticalAlignment='Center' TextElement.FontSize='13' TextElement.FontWeight='Medium'/>
          </StackPanel>
        </Grid>
        <ControlTemplate.Triggers>"
            + Hover() + Press("r", true) + @"
          <Trigger Property='duet:Design.Glyph' Value='{x:Null}'><Setter TargetName='glyph' Property='Visibility' Value='Collapsed'/></Trigger>
          <Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='0.45'/></Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate></Setter.Value></Setter>
    </Style>
    <Style x:Key='LinkHeading' TargetType='Button'>
      <Setter Property='Foreground' Value='{DynamicResource Text}'/><Setter Property='Cursor' Value='Hand'/><Setter Property='FocusVisualStyle' Value='{StaticResource FocusRing}'/><Setter Property='HorizontalAlignment' Value='Left'/>
      <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'>
        <StackPanel Orientation='Horizontal' Background='Transparent'>
          <ContentPresenter VerticalAlignment='Center' TextElement.FontSize='" + Number(DesignTokens.TypeScale.Body.Size) + @"' TextElement.FontWeight='SemiBold'/>
          <Path x:Name='chevron' Data='{DynamicResource Icon.Chevron}' Style='{StaticResource Icon}' Margin='0,1,0,0' RenderTransformOrigin='0.5,0.5'><Path.RenderTransform><RotateTransform Angle='-90'/></Path.RenderTransform></Path>
        </StackPanel>
        <ControlTemplate.Triggers>
          <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='chevron' Property='Stroke' Value='{DynamicResource Text}'/></Trigger>
          <Trigger Property='IsPressed' Value='True'><Setter Property='Opacity' Value='0.75'/></Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate></Setter.Value></Setter>
    </Style>
    <Style x:Key='Switch' TargetType='ToggleButton'>
      <Setter Property='Cursor' Value='Hand'/><Setter Property='FocusVisualStyle' Value='{StaticResource FocusRing}'/><Setter Property='Margin' Value='0,0,0," + Number(DesignTokens.Space.M) + @"'/><Setter Property='Foreground' Value='{DynamicResource Text}'/>
      <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ToggleButton'>
        <DockPanel Background='Transparent'>
          <Grid x:Name='track' DockPanel.Dock='Right' Width='40' Height='22' Margin='16,1,0,0' VerticalAlignment='Top'>
            <Border CornerRadius='11' Background='{DynamicResource SurfaceOverlay}' BorderBrush='{DynamicResource OutlineStrong}' BorderThickness='1'/>
            <Border x:Name='on' CornerRadius='11' Background='{DynamicResource Accent}' BorderBrush='{DynamicResource Accent}' BorderThickness='1' Opacity='0'/>
            <Grid x:Name='knob' Width='14' Height='14' Margin='4,0' HorizontalAlignment='Left'>
              <Grid.RenderTransform><TranslateTransform x:Name='slide'/></Grid.RenderTransform>
              <Ellipse x:Name='thumb' Fill='{DynamicResource TextMuted}'/>
              <Ellipse x:Name='thumbOn' Fill='{DynamicResource OnAccent}' Opacity='0'/>
            </Grid>
          </Grid>
          <StackPanel>
            <ContentPresenter TextElement.FontSize='" + Number(DesignTokens.TypeScale.Body.Size) + @"' TextElement.Foreground='{TemplateBinding Foreground}'>
              <ContentPresenter.Resources><Style TargetType='TextBlock'><Setter Property='TextWrapping' Value='Wrap'/></Style></ContentPresenter.Resources>
            </ContentPresenter>
            <TextBlock x:Name='detail' Text='{TemplateBinding Tag}' FontSize='13' LineHeight='19' Foreground='{DynamicResource TextMuted}' TextWrapping='Wrap' Margin='0,2,0,0'/>
          </StackPanel>
        </DockPanel>
        <ControlTemplate.Triggers>
          <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='thumb' Property='Fill' Value='{DynamicResource Text}'/></Trigger>
          <Trigger Property='IsChecked' Value='True'>
            <Setter TargetName='on' Property='Opacity' Value='1'/><Setter TargetName='thumbOn' Property='Opacity' Value='1'/><Setter TargetName='knob' Property='HorizontalAlignment' Value='Right'/>"
            + (Animates ? "<Trigger.EnterActions>" + Tween("on", "Opacity", 0, 1, DesignTokens.Motion.Normal) + Tween("thumbOn", "Opacity", 0, 1, DesignTokens.Motion.Normal) + Tween("slide", "X", -18, 0, DesignTokens.Motion.Normal)
                + "</Trigger.EnterActions><Trigger.ExitActions>" + Tween("on", "Opacity", 1, 0, DesignTokens.Motion.Normal) + Tween("thumbOn", "Opacity", 1, 0, DesignTokens.Motion.Normal) + Tween("slide", "X", 18, 0, DesignTokens.Motion.Normal) + "</Trigger.ExitActions>" : "") + @"
          </Trigger>"
            + Press("track") + @"
          <Trigger Property='Tag' Value='{x:Null}'><Setter TargetName='detail' Property='Visibility' Value='Collapsed'/></Trigger>
          <Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='0.45'/></Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate></Setter.Value></Setter>
    </Style>
    <Style x:Key='Bare' TargetType='Button'>
      <Setter Property='Cursor' Value='Hand'/><Setter Property='FocusVisualStyle' Value='{StaticResource FocusRing}'/>
      <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'>
        <Grid x:Name='r' Background='Transparent'><ContentPresenter/></Grid>
        <ControlTemplate.Triggers>"
            + Press() + @"
        </ControlTemplate.Triggers>
      </ControlTemplate></Setter.Value></Setter>
    </Style>
    <Style x:Key='FeedRow' TargetType='Border'>
      <Setter Property='CornerRadius' Value='" + Number(DesignTokens.Radius.M) + @"'/><Setter Property='Padding' Value='12,8'/><Setter Property='Margin' Value='0,0,0,2'/><Setter Property='Background' Value='Transparent'/>
      <Style.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter Property='Background' Value='{DynamicResource Surface}'/></Trigger></Style.Triggers>
    </Style>
    <Style x:Key='SegmentItem' TargetType='RadioButton'>
      <Setter Property='Foreground' Value='{DynamicResource TextMuted}'/><Setter Property='Cursor' Value='Hand'/><Setter Property='FocusVisualStyle' Value='{StaticResource FocusRing}'/>
      <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='RadioButton'>
        <Grid x:Name='r'>
          <Border x:Name='h' Background='{DynamicResource SurfaceOverlay}' CornerRadius='5' Opacity='0' IsHitTestVisible='False'/>
          <Border Background='Transparent' CornerRadius='5' Padding='12,5' MinHeight='30'>
            <Grid HorizontalAlignment='Center' VerticalAlignment='Center'><ContentPresenter TextElement.FontSize='13' TextElement.FontWeight='SemiBold' Visibility='Hidden'/><ContentPresenter x:Name='label' TextElement.FontSize='13' TextElement.FontWeight='Medium'/></Grid>
          </Border>
        </Grid>
        <ControlTemplate.Triggers>
          <MultiTrigger><MultiTrigger.Conditions><Condition Property='IsMouseOver' Value='True'/><Condition Property='IsChecked' Value='False'/></MultiTrigger.Conditions>
            <Setter TargetName='h' Property='Opacity' Value='0.5'/><Setter Property='Foreground' Value='{DynamicResource Text}'/>" + Transition("MultiTrigger", "h", "Opacity", 0, 0.5) + @"
          </MultiTrigger>"
            + Press() + @"
          <Trigger Property='IsChecked' Value='True'><Setter Property='Foreground' Value='{DynamicResource Text}'/><Setter TargetName='label' Property='TextElement.FontWeight' Value='SemiBold'/></Trigger>
          <Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='0.4'/></Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate></Setter.Value></Setter>
    </Style>
    <Style x:Key='SegmentGroup' TargetType='Border'>
      <Setter Property='Background' Value='{DynamicResource SurfaceRaised}'/><Setter Property='CornerRadius' Value='" + Number(DesignTokens.Radius.S) + @"'/><Setter Property='Padding' Value='3'/>
      <Setter Property='HorizontalAlignment' Value='Left'/><Setter Property='Margin' Value='0,8,0,0'/><Setter Property='duet:Design.Slides' Value='True'/>
    </Style>
    <Style x:Key='RailItem' TargetType='RadioButton'>
      <Setter Property='Foreground' Value='{DynamicResource TextMuted}'/><Setter Property='Cursor' Value='Hand'/><Setter Property='FocusVisualStyle' Value='{StaticResource FocusRing}'/>
      <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='RadioButton'>
        <Grid x:Name='r' Background='Transparent' Width='40' Height='36'>
          <Border x:Name='h' Background='{DynamicResource SurfaceRaised}' CornerRadius='" + Number(DesignTokens.Radius.S) + @"' Opacity='0' IsHitTestVisible='False'/>
          <Border x:Name='sel' Background='{DynamicResource SurfaceOverlay}' CornerRadius='" + Number(DesignTokens.Radius.S) + @"' Opacity='0' IsHitTestVisible='False'/>
          <Path Data='{Binding (duet:Design.Glyph), RelativeSource={RelativeSource TemplatedParent}}' Style='{StaticResource Icon}' Stroke='{TemplateBinding Foreground}' HorizontalAlignment='Center' VerticalAlignment='Center'/>
          <Border x:Name='count' Background='{DynamicResource Accent}' CornerRadius='7' MinWidth='14' Height='14' Padding='3,0' HorizontalAlignment='Right' VerticalAlignment='Top' IsHitTestVisible='False'>
            <TextBlock Text='{Binding (duet:Design.Badge), RelativeSource={RelativeSource TemplatedParent}}' FontSize='9' FontWeight='SemiBold' Foreground='{DynamicResource OnAccent}' VerticalAlignment='Center' HorizontalAlignment='Center'/>
          </Border>
        </Grid>
        <ControlTemplate.Triggers>
          <Trigger Property='duet:Design.Badge' Value='{x:Null}'><Setter TargetName='count' Property='Visibility' Value='Collapsed'/></Trigger>"
            + Hover("h", "<Setter Property='Foreground' Value='{DynamicResource Text}'/>") + Press() + @"
          <Trigger Property='IsChecked' Value='True'><Setter Property='Foreground' Value='{DynamicResource Text}'/><Setter TargetName='sel' Property='Opacity' Value='1'/>" + Transition("Trigger", "sel", "Opacity", 0, 1) + @"</Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate></Setter.Value></Setter>
    </Style>
    <Style x:Key='NavItem' TargetType='RadioButton'>
      <Setter Property='Foreground' Value='{DynamicResource TextMuted}'/><Setter Property='Cursor' Value='Hand'/><Setter Property='FocusVisualStyle' Value='{StaticResource FocusRing}'/>
      <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='RadioButton'>
        <Grid x:Name='r' Background='Transparent' Height='40'>
          <Border x:Name='h' Background='{DynamicResource Surface}' CornerRadius='" + Number(DesignTokens.Radius.M) + @"' Opacity='0' IsHitTestVisible='False'/>
          <Border x:Name='sel' Background='{DynamicResource SurfaceRaised}' CornerRadius='" + Number(DesignTokens.Radius.M) + @"' Opacity='0' IsHitTestVisible='False'/>
          <DockPanel Margin='12,0'>
            <Path DockPanel.Dock='Left' Data='{Binding (duet:Design.Glyph), RelativeSource={RelativeSource TemplatedParent}}' Style='{StaticResource Icon}' Stroke='{TemplateBinding Foreground}' VerticalAlignment='Center'/>
            <Border x:Name='count' DockPanel.Dock='Right' Background='{DynamicResource Accent}' CornerRadius='9' MinWidth='18' Height='18' Padding='5,0' VerticalAlignment='Center' IsHitTestVisible='False'>
              <TextBlock Text='{Binding (duet:Design.Badge), RelativeSource={RelativeSource TemplatedParent}}' FontSize='11' FontWeight='SemiBold' Foreground='{DynamicResource OnAccent}' VerticalAlignment='Center' HorizontalAlignment='Center'/>
            </Border>
            <ContentPresenter Margin='12,0,8,0' VerticalAlignment='Center' TextElement.FontSize='14' TextElement.FontWeight='Medium'><ContentPresenter.Resources><Style TargetType='TextBlock'><Setter Property='TextTrimming' Value='CharacterEllipsis'/></Style></ContentPresenter.Resources></ContentPresenter>
          </DockPanel>
        </Grid>
        <ControlTemplate.Triggers>
          <Trigger Property='duet:Design.Badge' Value='{x:Null}'><Setter TargetName='count' Property='Visibility' Value='Collapsed'/></Trigger>"
            + Hover("h", "<Setter Property='Foreground' Value='{DynamicResource Text}'/>") + Press() + @"
          <Trigger Property='IsChecked' Value='True'><Setter Property='Foreground' Value='{DynamicResource Text}'/><Setter TargetName='sel' Property='Opacity' Value='1'/>" + Transition("Trigger", "sel", "Opacity", 0, 1) + @"</Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate></Setter.Value></Setter>
    </Style>
    <Style x:Key='SearchBox' TargetType='Button'>
      <Setter Property='Foreground' Value='{DynamicResource TextMuted}'/><Setter Property='Cursor' Value='Hand'/><Setter Property='FocusVisualStyle' Value='{StaticResource FocusRing}'/><Setter Property='Height' Value='38'/>
      <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'>
        <Grid x:Name='r'>
          <Border Background='{DynamicResource Surface}' CornerRadius='" + Number(DesignTokens.Radius.M) + @"'/>
          <Border x:Name='h' Background='{DynamicResource SurfaceRaised}' CornerRadius='" + Number(DesignTokens.Radius.M) + @"' Opacity='0' IsHitTestVisible='False'/>
          <DockPanel Margin='8,0'>
            <Path DockPanel.Dock='Left' Data='{DynamicResource Icon.Search}' Style='{StaticResource Icon}' VerticalAlignment='Center'/>
            <TextBlock x:Name='keys' DockPanel.Dock='Right' Text='{TemplateBinding Tag}' FontSize='12' Foreground='{DynamicResource TextMuted}' VerticalAlignment='Center' Margin='0,0,4,0'/>
            <ContentPresenter x:Name='label' Margin='8,0,24,0' VerticalAlignment='Center' TextElement.FontSize='14'/>
          </DockPanel>
        </Grid>
        <ControlTemplate.Triggers>"
            + Hover("h", "<Setter Property='Foreground' Value='{DynamicResource Text}'/>") + Press() + @"
          <Trigger Property='Tag' Value='{x:Null}'><Setter TargetName='keys' Property='Visibility' Value='Collapsed'/></Trigger>
          <Trigger Property='Content' Value='{x:Null}'><Setter TargetName='label' Property='Visibility' Value='Collapsed'/></Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate></Setter.Value></Setter>
    </Style>
    <Style x:Key='Tile' TargetType='Button'>
      <Setter Property='Foreground' Value='{DynamicResource Text}'/><Setter Property='Background' Value='{DynamicResource Surface}'/><Setter Property='Cursor' Value='Hand'/><Setter Property='FocusVisualStyle' Value='{StaticResource FocusRing}'/>
      <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'>
        <Grid x:Name='r' RenderTransformOrigin='0.5,0.5'><Grid.RenderTransform><ScaleTransform x:Name='press'/></Grid.RenderTransform>
          <Border Background='{TemplateBinding Background}' CornerRadius='" + Number(DesignTokens.Radius.L) + @"'/>
          <Border x:Name='h' Background='{TemplateBinding Foreground}' CornerRadius='" + Number(DesignTokens.Radius.L) + @"' Opacity='0' IsHitTestVisible='False'/>
          <DockPanel Margin='16,14' LastChildFill='False'>
            <Path DockPanel.Dock='Top' Data='{Binding (duet:Design.Glyph), RelativeSource={RelativeSource TemplatedParent}}' Style='{StaticResource Icon}' Stroke='{TemplateBinding Foreground}' HorizontalAlignment='Left'/>
            <TextBlock x:Name='detail' DockPanel.Dock='Bottom' Text='{TemplateBinding Tag}' FontSize='12' LineHeight='16' Opacity='0.65' TextTrimming='CharacterEllipsis'/>
            <ContentPresenter DockPanel.Dock='Bottom' TextElement.FontSize='14' TextElement.FontWeight='SemiBold'><ContentPresenter.Resources><Style TargetType='TextBlock'><Setter Property='TextTrimming' Value='CharacterEllipsis'/></Style></ContentPresenter.Resources></ContentPresenter>
          </DockPanel>
        </Grid>
        <ControlTemplate.Triggers>
          <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='h' Property='Opacity' Value='0.05'/>" + Transition("Trigger", "h", "Opacity", 0, 0.05) + "</Trigger>"
            + Press("r", true) + @"
          <Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='0.45'/></Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate></Setter.Value></Setter>
    </Style>
    <Style x:Key='Card' TargetType='Button'>
      <Setter Property='Cursor' Value='Hand'/><Setter Property='FocusVisualStyle' Value='{StaticResource FocusRing}'/>
      <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'>
        <Grid x:Name='r'>
          <Border Background='{DynamicResource Surface}' CornerRadius='" + Number(DesignTokens.Radius.L) + @"'/>
          <Border x:Name='h' Background='{DynamicResource SurfaceRaised}' CornerRadius='" + Number(DesignTokens.Radius.L) + @"' Opacity='0' IsHitTestVisible='False'/>
        </Grid>
        <ControlTemplate.Triggers>"
            + Hover() + Press() + @"
        </ControlTemplate.Triggers>
      </ControlTemplate></Setter.Value></Setter>
    </Style>
    <Style x:Key='TileMore' TargetType='Button'>
      <Setter Property='Cursor' Value='Hand'/><Setter Property='FocusVisualStyle' Value='{StaticResource FocusRing}'/><Setter Property='Width' Value='36'/><Setter Property='Height' Value='36'/><Setter Property='Margin' Value='8'/><Setter Property='HorizontalAlignment' Value='Right'/><Setter Property='VerticalAlignment' Value='Top'/>
      <Setter Property='Foreground' Value='{DynamicResource TextMuted}'/>
      <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'>
        <Grid x:Name='r' Background='Transparent'>
          <Border x:Name='h' Background='{DynamicResource SurfaceOverlay}' CornerRadius='" + Number(DesignTokens.Radius.S) + @"' Opacity='0' IsHitTestVisible='False'/>
          <Path x:Name='arrow' Data='{DynamicResource Icon.Chevron}' Style='{StaticResource Icon}' Stroke='{TemplateBinding Foreground}' HorizontalAlignment='Center' VerticalAlignment='Center' RenderTransformOrigin='0.5,0.5' Visibility='Hidden'><Path.RenderTransform><RotateTransform Angle='-90'/></Path.RenderTransform></Path>
          <Border x:Name='count' Background='{DynamicResource Accent}' CornerRadius='9' MinWidth='18' Height='18' Padding='5,0' HorizontalAlignment='Center' VerticalAlignment='Center' IsHitTestVisible='False'>
            <TextBlock Text='{Binding (duet:Design.Badge), RelativeSource={RelativeSource TemplatedParent}}' FontSize='11' FontWeight='SemiBold' Foreground='{DynamicResource OnAccent}' VerticalAlignment='Center' HorizontalAlignment='Center'/>
          </Border>
        </Grid>
        <ControlTemplate.Triggers>"
            + Hover("h", "<Setter TargetName='arrow' Property='Stroke' Value='{DynamicResource Text}'/>") + Press() + @"
          <Trigger Property='duet:Design.Badge' Value='{x:Null}'><Setter TargetName='count' Property='Visibility' Value='Collapsed'/><Setter TargetName='arrow' Property='Visibility' Value='Visible'/></Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate></Setter.Value></Setter>
    </Style>
    <Style x:Key='Disclosure' TargetType='Expander'>
      <Setter Property='Foreground' Value='{DynamicResource Text}'/>
      <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Expander'>
        <StackPanel>
          <ToggleButton x:Name='head' IsChecked='{Binding IsExpanded, RelativeSource={RelativeSource TemplatedParent}, Mode=TwoWay}' Cursor='Hand' FocusVisualStyle='{StaticResource FocusRing}'
                        AutomationProperties.Name='{Binding Header, RelativeSource={RelativeSource TemplatedParent}}' HorizontalAlignment='Stretch'>
            <ToggleButton.Template><ControlTemplate TargetType='ToggleButton'>
              <DockPanel Background='Transparent'>
                <Path x:Name='chevron' DockPanel.Dock='Right' Data='{DynamicResource Icon.Chevron}' Style='{StaticResource Icon}' Margin='8,0,0,0' RenderTransformOrigin='0.5,0.5'><Path.RenderTransform><RotateTransform x:Name='turn' Angle='0'/></Path.RenderTransform></Path>
                <TextBlock DockPanel.Dock='Right' Style='{StaticResource Muted}' Text='{Binding Tag, RelativeSource={RelativeSource AncestorType=Expander}}' VerticalAlignment='Center' Margin='12,0,0,0'/>
                <ContentPresenter VerticalAlignment='Center' TextElement.FontSize='15' TextElement.FontWeight='SemiBold' TextElement.Foreground='{DynamicResource Text}'/>
              </DockPanel>
              <ControlTemplate.Triggers>
                " + Turn() + @"
                <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='chevron' Property='Stroke' Value='{DynamicResource Text}'/></Trigger>
                <Trigger Property='IsPressed' Value='True'><Setter Property='Opacity' Value='0.75'/></Trigger>
              </ControlTemplate.Triggers>
            </ControlTemplate></ToggleButton.Template>
            <ContentPresenter ContentSource='Header' TextElement.FontSize='15' TextElement.FontWeight='SemiBold' TextElement.Foreground='{DynamicResource Text}'/>
          </ToggleButton>
          <ContentPresenter x:Name='body' Margin='0,14,0,0' Visibility='Collapsed'><ContentPresenter.LayoutTransform><ScaleTransform x:Name='squash'/></ContentPresenter.LayoutTransform></ContentPresenter>
        </StackPanel>
        <ControlTemplate.Triggers><Trigger Property='IsExpanded' Value='True'><Setter TargetName='body' Property='Visibility' Value='Visible'/>" + Unfold() + @"</Trigger></ControlTemplate.Triggers>
      </ControlTemplate></Setter.Value></Setter>
    </Style>
    <Style x:Key='Empty' TargetType='ContentControl'>
      <Setter Property='Focusable' Value='False'/><Setter Property='Padding' Value='0,32'/>
      <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ContentControl'>
        <StackPanel Margin='{TemplateBinding Padding}' HorizontalAlignment='Center' MaxWidth='320'>
          <Border x:Name='medallion' Width='44' Height='44' CornerRadius='22' Background='{DynamicResource SurfaceRaised}' HorizontalAlignment='Center' Margin='0,0,0,12'>
            <Viewbox Width='20' Height='20'><Path Data='{Binding (duet:Design.Glyph), RelativeSource={RelativeSource TemplatedParent}}' Style='{StaticResource Icon}'/></Viewbox>
          </Border>
          <ContentPresenter HorizontalAlignment='Center' TextElement.FontSize='15' TextElement.FontWeight='Medium' TextElement.Foreground='{DynamicResource Text}'/>
          <TextBlock x:Name='hint' Text='{TemplateBinding Tag}' FontSize='13' LineHeight='19' Foreground='{DynamicResource TextMuted}' TextWrapping='Wrap' TextAlignment='Center' Margin='0,4,0,0'/>
        </StackPanel>
        <ControlTemplate.Triggers>
          <Trigger Property='duet:Design.Glyph' Value='{x:Null}'><Setter TargetName='medallion' Property='Visibility' Value='Collapsed'/></Trigger>
          <Trigger Property='Tag' Value='{x:Null}'><Setter TargetName='hint' Property='Visibility' Value='Collapsed'/></Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate></Setter.Value></Setter>
    </Style>
    <Style x:Key='Skeleton' TargetType='Border'>
      <Setter Property='Background' Value='{DynamicResource SurfaceOverlay}'/><Setter Property='CornerRadius' Value='6'/><Setter Property='Height' Value='14'/><Setter Property='Margin' Value='0,0,0,10'/><Setter Property='HorizontalAlignment' Value='Stretch'/>" + Shimmer() + @"
    </Style>
    <Style x:Key='SettingsSheet' TargetType='Border'>
      <Setter Property='Background' Value='{DynamicResource Surface}'/><Setter Property='CornerRadius' Value='" + Number(DesignTokens.Radius.L) + @"'/>
      <Setter Property='Padding' Value='20,4'/><Setter Property='Margin' Value='0,0,0," + Number(DesignTokens.Space.L) + @"'/>
    </Style>
    <Style x:Key='SettingRow' TargetType='Border'>
      <Setter Property='BorderBrush' Value='{DynamicResource Outline}'/><Setter Property='BorderThickness' Value='0,0,0,1'/><Setter Property='Padding' Value='0,12'/>
    </Style>
    <Style x:Key='SettingLabel' TargetType='TextBlock' BasedOn='{StaticResource Body}'><Setter Property='VerticalAlignment' Value='Center'/></Style>
"
            + FieldStyle("Field", "TextBox", "<TextBlock x:Name='hint' Text='{TemplateBinding Tag}' Foreground='{DynamicResource TextFaint}' FontSize='14' Margin='2,0' Visibility='Collapsed' IsHitTestVisible='False'/>", "<Trigger Property='Text' Value=''><Setter TargetName='hint' Property='Visibility' Value='Visible'/></Trigger>") + FieldStyle("Secret", "PasswordBox") + @"
    <Style x:Key='SeekRepeat' TargetType='RepeatButton'>
      <Setter Property='Focusable' Value='False'/><Setter Property='OverridesDefaultStyle' Value='True'/>
      <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='RepeatButton'>
        <Border Background='Transparent'><Border Height='4' CornerRadius='2' Background='{TemplateBinding Background}' VerticalAlignment='Center'/></Border>
      </ControlTemplate></Setter.Value></Setter>
    </Style>
    <Style x:Key='Seek' TargetType='Slider'>
      <Setter Property='FocusVisualStyle' Value='{StaticResource FocusRing}'/><Setter Property='IsMoveToPointEnabled' Value='True'/><Setter Property='Cursor' Value='Hand'/>
      <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Slider'>
        <Track x:Name='PART_Track' Height='20'>
          <Track.DecreaseRepeatButton><RepeatButton Command='Slider.DecreaseLarge' Style='{StaticResource SeekRepeat}' Background='{DynamicResource Accent}'/></Track.DecreaseRepeatButton>
          <Track.IncreaseRepeatButton><RepeatButton Command='Slider.IncreaseLarge' Style='{StaticResource SeekRepeat}' Background='{DynamicResource SurfaceOverlay}'/></Track.IncreaseRepeatButton>
          <Track.Thumb><Thumb><Thumb.Template><ControlTemplate TargetType='Thumb'>
            <Ellipse x:Name='t' Width='14' Height='14' Fill='{DynamicResource Text}'/>
            <ControlTemplate.Triggers><Trigger Property='IsDragging' Value='True'><Setter TargetName='t' Property='Fill' Value='{DynamicResource Accent}'/></Trigger></ControlTemplate.Triggers>
          </ControlTemplate></Thumb.Template></Thumb></Track.Thumb>
        </Track>
      </ControlTemplate></Setter.Value></Setter>
    </Style>
    <Style x:Key='Progress' TargetType='ProgressBar'>
      <Setter Property='Height' Value='6'/><Setter Property='Maximum' Value='1'/><Setter Property='Focusable' Value='False'/><Setter Property='duet:Design.Eases' Value='True'/>
      <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ProgressBar'>
        <Grid>
          <Border CornerRadius='3' Background='{DynamicResource SurfaceOverlay}'/>
          <Border CornerRadius='3' Background='{DynamicResource Accent}' IsHitTestVisible='False' RenderTransformOrigin='0,0.5'><Border.RenderTransform><ScaleTransform x:Name='fill' ScaleX='0.001'/></Border.RenderTransform></Border>
        </Grid>
      </ControlTemplate></Setter.Value></Setter>
    </Style>
    <Style x:Key='Scroller' TargetType='ScrollViewer'>
      <Setter Property='Focusable' Value='False'/><Setter Property='VerticalScrollBarVisibility' Value='Auto'/><Setter Property='HorizontalScrollBarVisibility' Value='Disabled'/>
      <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ScrollViewer'>
        <Grid Background='Transparent'>
          <ScrollContentPresenter Margin='{TemplateBinding Padding}' CanContentScroll='{TemplateBinding CanContentScroll}'/>
          <ScrollBar x:Name='PART_VerticalScrollBar' HorizontalAlignment='Right' Margin='0,4,4,4' Value='{TemplateBinding VerticalOffset}' Maximum='{TemplateBinding ScrollableHeight}'
                     ViewportSize='{TemplateBinding ViewportHeight}' Visibility='{TemplateBinding ComputedVerticalScrollBarVisibility}'/>
        </Grid>
      </ControlTemplate></Setter.Value></Setter>
    </Style>
    <Style x:Key='Row' TargetType='ListBoxItem'>
      <Setter Property='FocusVisualStyle' Value='{StaticResource FocusRing}'/><Setter Property='Padding' Value='10,8'/><Setter Property='Foreground' Value='{DynamicResource Text}'/><Setter Property='HorizontalContentAlignment' Value='Stretch'/>
      <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ListBoxItem'>
        <Grid Background='Transparent'>
          <Border x:Name='h' Background='{DynamicResource SurfaceRaised}' CornerRadius='" + Number(DesignTokens.Radius.S) + @"' Opacity='0' IsHitTestVisible='False'/>
          <Border x:Name='sel' Background='{DynamicResource SurfaceOverlay}' CornerRadius='" + Number(DesignTokens.Radius.S) + @"' Opacity='0' IsHitTestVisible='False'>
            <Border Width='3' CornerRadius='2' Background='{DynamicResource Accent}' HorizontalAlignment='Left' Margin='0,10'/>
          </Border>
          <Border Padding='{TemplateBinding Padding}'><ContentPresenter/></Border>
        </Grid>
        <ControlTemplate.Triggers>"
            + Hover() + @"
          <Trigger Property='IsSelected' Value='True'><Setter TargetName='sel' Property='Opacity' Value='1'/>" + Transition("Trigger", "sel", "Opacity", 0, 1) + @"</Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate></Setter.Value></Setter>
    </Style>
    <Style x:Key='ListRow' TargetType='ListBoxItem' BasedOn='{StaticResource Row}'><Setter Property='duet:Design.Arrives' Value='True'/></Style>
    <Style x:Key='RowButton' TargetType='Button'>
      <Setter Property='Cursor' Value='Hand'/><Setter Property='HorizontalContentAlignment' Value='Stretch'/><Setter Property='FocusVisualStyle' Value='{StaticResource FocusRing}'/>
      <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'>
        <Grid x:Name='r' Background='Transparent'>
          <Border x:Name='h' Background='{DynamicResource SurfaceRaised}' CornerRadius='" + Number(DesignTokens.Radius.S) + @"' Margin='-8,-2' Opacity='0' IsHitTestVisible='False'/>
          <ContentPresenter/>
        </Grid>
        <ControlTemplate.Triggers>"
            + Hover() + Press() + @"
        </ControlTemplate.Triggers>
      </ControlTemplate></Setter.Value></Setter>
    </Style>
    <Style x:Key='List' TargetType='ListBox'>
      <Setter Property='Background' Value='Transparent'/><Setter Property='BorderThickness' Value='0'/><Setter Property='ItemContainerStyle' Value='{StaticResource ListRow}'/>
      <Setter Property='VirtualizingPanel.IsVirtualizing' Value='True'/><Setter Property='VirtualizingPanel.VirtualizationMode' Value='Recycling'/><Setter Property='ScrollViewer.HorizontalScrollBarVisibility' Value='Disabled'/>
      <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ListBox'>
        <ScrollViewer Style='{StaticResource Scroller}' Focusable='False'><ItemsPresenter/></ScrollViewer>
      </ControlTemplate></Setter.Value></Setter>
    </Style>
    <Style x:Key='Invisible' TargetType='RepeatButton'><Setter Property='Focusable' Value='False'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='RepeatButton'><Border Background='Transparent'/></ControlTemplate></Setter.Value></Setter></Style>
    <Style TargetType='ScrollBar'>
      <Setter Property='Width' Value='6'/><Setter Property='MinWidth' Value='6'/>
      <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ScrollBar'>
        <Track x:Name='PART_Track' IsDirectionReversed='True'>
          <Track.DecreaseRepeatButton><RepeatButton Command='ScrollBar.PageUpCommand' Style='{StaticResource Invisible}'/></Track.DecreaseRepeatButton>
          <Track.IncreaseRepeatButton><RepeatButton Command='ScrollBar.PageDownCommand' Style='{StaticResource Invisible}'/></Track.IncreaseRepeatButton>
          <Track.Thumb><Thumb><Thumb.Template><ControlTemplate TargetType='Thumb'>
            <Border x:Name='t' CornerRadius='3' Background='{DynamicResource OutlineStrong}'/>
            <ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='t' Property='Background' Value='{DynamicResource TextMuted}'/></Trigger></ControlTemplate.Triggers>
          </ControlTemplate></Thumb.Template></Thumb></Track.Thumb>
        </Track>
      </ControlTemplate></Setter.Value></Setter>
    </Style>
    <Style TargetType='ToolTip'>
      <Setter Property='Foreground' Value='{DynamicResource Text}'/><Setter Property='FontSize' Value='12'/>
      <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ToolTip'>
        <Border Background='{DynamicResource SurfaceOverlay}' CornerRadius='6' Padding='8,4'><Border.LayoutTransform><ScaleTransform ScaleX='{Binding ScaleX, Source={x:Static duet:Design.Zoom}}' ScaleY='{Binding ScaleY, Source={x:Static duet:Design.Zoom}}'/></Border.LayoutTransform><ContentPresenter/></Border>
      </ControlTemplate></Setter.Value></Setter><Style.Triggers>" + Appear() + @"</Style.Triggers>
    </Style>
    <Style TargetType='ContextMenu'>
      <Setter Property='Foreground' Value='{DynamicResource Text}'/><Setter Property='FontSize' Value='14'/>
      <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ContextMenu'>
        <Border Background='{DynamicResource SurfaceRaised}' BorderBrush='{DynamicResource Outline}' BorderThickness='1' CornerRadius='" + Number(DesignTokens.Radius.M) + @"' Padding='4'><Border.LayoutTransform><ScaleTransform ScaleX='{Binding ScaleX, Source={x:Static duet:Design.Zoom}}' ScaleY='{Binding ScaleY, Source={x:Static duet:Design.Zoom}}'/></Border.LayoutTransform><StackPanel IsItemsHost='True'/></Border>
      </ControlTemplate></Setter.Value></Setter><Style.Triggers>" + Appear() + @"</Style.Triggers>
    </Style>
    <Style TargetType='MenuItem'>
      <Setter Property='Foreground' Value='{DynamicResource Text}'/>
      <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='MenuItem'>
        <Border x:Name='b' Background='Transparent' CornerRadius='6' Padding='12,7' MinWidth='160'><ContentPresenter ContentSource='Header'/></Border>
        <ControlTemplate.Triggers>
          <Trigger Property='IsHighlighted' Value='True'><Setter TargetName='b' Property='Background' Value='{DynamicResource SurfaceOverlay}'/></Trigger>
          <Trigger Property='IsEnabled' Value='False'><Setter Property='Foreground' Value='{DynamicResource TextFaint}'/></Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate></Setter.Value></Setter>
    </Style>
</ResourceDictionary>";

        static ResourceDictionary Build()
        {
            styledAnimated = Animates;
            var dictionary = (ResourceDictionary)XamlReader.Parse(Styles);
            foreach (var field in typeof(DesignIcons).GetFields(BindingFlags.Public | BindingFlags.Static).Where(field => field.FieldType == typeof(string)))
            {
                var geometry = Geometry.Parse((string)field.GetValue(null));
                geometry.Freeze();
                dictionary["Icon." + field.Name] = geometry;
            }
            Apply(dictionary);
            SystemEvents.UserPreferenceChanged += (s, e) =>
            {
                if (styledAnimated != Animates)
                {
                    styledAnimated = Animates;
                    foreach (System.Collections.DictionaryEntry entry in (ResourceDictionary)XamlReader.Parse(Styles)) Shared[entry.Key] = entry.Value;
                }
                if (e.Category != UserPreferenceCategory.General && e.Category != UserPreferenceCategory.Color) return;
                Apply(Shared);
                ThemeChanged?.Invoke();
            };
            return dictionary;
        }

        static bool styledAnimated;

        static string theme = "system";

        public static void Use(string choice)
        {
            theme = choice;
            Apply(Shared);
            ThemeChanged?.Invoke();
        }

        static bool SystemUsesDark()
        {
            if (theme != "system") return theme == "dark";
            using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                return !(key?.GetValue("AppsUseLightTheme") is int light) || light == 0;
        }

        static void Apply(ResourceDictionary dictionary)
        {
            Dark = SystemUsesDark();
            var palette = Dark ? typeof(DesignTokens.Dark) : typeof(DesignTokens.Light);
            foreach (var field in palette.GetFields(BindingFlags.Public | BindingFlags.Static))
            {
                var brush = SystemParameters.HighContrast ? HighContrast(field.Name) : new SolidColorBrush((Color)ColorConverter.ConvertFromString((string)field.GetValue(null)));
                brush.Freeze();
                dictionary[field.Name] = brush;
            }
            var line = ((SolidColorBrush)dictionary["Warning"]).Clone();
            line.Opacity = SystemParameters.HighContrast ? 1 : 0.35;
            line.Freeze();
            dictionary["WarningLine"] = line;
            dictionary["Backdrop"] = dictionary["Background"];
        }

        static SolidColorBrush HighContrast(string token) =>
            token == "Text" || token == "TextMuted" || token == "TextFaint" || token == "OnAccent2" ? SystemColors.WindowTextBrush
            : token == "Accent" || token == "Accent2" || token == "Positive" || token == "Warning" || token == "Danger" || token == "Outline" || token == "OutlineStrong" ? SystemColors.HighlightBrush
            : token == "OnAccent" ? SystemColors.HighlightTextBrush
            : SystemColors.WindowBrush;

        public static FrameworkElement Parse(string content)
        {
            var root = (FrameworkElement)XamlReader.Parse(
                "<Border " + Namespaces + " TextElement.FontFamily='Segoe UI Variable Text, Segoe UI' TextElement.Foreground='{DynamicResource Text}'>"
                + content + "</Border>");
            root.Resources.MergedDictionaries.Add(Shared);
            return root;
        }

        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

        [StructLayout(LayoutKind.Sequential)]
        struct Margins
        {
            public int Left, Right, Top, Bottom;
        }

        [DllImport("dwmapi.dll")]
        static extern int DwmExtendFrameIntoClientArea(IntPtr window, ref Margins margins);

        public static void Chrome(Window window)
        {
            window.Resources.MergedDictionaries.Add(Shared);
            window.SetResourceReference(Control.BackgroundProperty, "Background");
            Action apply = () =>
            {
                var handle = new WindowInteropHelper(window).Handle;
                if (handle == IntPtr.Zero) return;
                var dark = Dark && !SystemParameters.HighContrast ? 1 : 0;
                DwmSetWindowAttribute(handle, 20, ref dark, sizeof(int));
            };
            window.SourceInitialized += (s, e) =>
            {
                apply();
                var handle = new WindowInteropHelper(window).Handle;
                var mica = 2;
                if (Environment.OSVersion.Version.Build < 22621 || SystemParameters.HighContrast || DwmSetWindowAttribute(handle, 38, ref mica, sizeof(int)) != 0) return;
                var frame = new Margins { Left = -1, Right = -1, Top = -1, Bottom = -1 };
                DwmExtendFrameIntoClientArea(handle, ref frame);
                HwndSource.FromHwnd(handle).CompositionTarget.BackgroundColor = Colors.Transparent;
                window.Background = Brushes.Transparent;
                window.Resources["Backdrop"] = Brushes.Transparent;
            };
            ThemeChanged += apply;
            window.Closed += (s, e) => ThemeChanged -= apply;
        }
    }
}
