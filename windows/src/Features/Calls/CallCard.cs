using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace Duet
{
    sealed class CallCard : Window
    {
        const double Gap = 8;
        const double Slide = 48;

        static readonly string[] QuickReplies =
        {
            "Can't talk right now. I'll call you back.",
            "I'm in a meeting. Can I call you later?",
            "Call me back in a few minutes."
        };

        static readonly string Layout = @"
<Border x:Name='Shell' Margin='20' Width='368' CornerRadius='16' Background='{DynamicResource Surface}' BorderBrush='{DynamicResource OutlineStrong}' BorderThickness='1'>
  <Border.Effect><DropShadowEffect BlurRadius='24' ShadowDepth='4' Direction='270' Opacity='0.35' Color='Black'/></Border.Effect>
  <StackPanel Margin='16'>
    <DockPanel>
      <Grid DockPanel.Dock='Left' Width='76' Height='76' Margin='0,0,14,0'>
        <Ellipse x:Name='PulseA' Width='56' Height='56' Stroke='{DynamicResource Positive}' StrokeThickness='2' Opacity='0' RenderTransformOrigin='0.5,0.5'><Ellipse.RenderTransform><ScaleTransform/></Ellipse.RenderTransform></Ellipse>
        <Ellipse x:Name='PulseB' Width='56' Height='56' Stroke='{DynamicResource Positive}' StrokeThickness='2' Opacity='0' RenderTransformOrigin='0.5,0.5'><Ellipse.RenderTransform><ScaleTransform/></Ellipse.RenderTransform></Ellipse>
        <Ellipse Width='56' Height='56' Fill='{DynamicResource SurfaceOverlay}'/>
        <Path x:Name='Glyph' Style='{DynamicResource Icon}' Data='{DynamicResource Icon.Call}' HorizontalAlignment='Center' VerticalAlignment='Center'/>
        <Ellipse x:Name='Photo' Width='56' Height='56' Visibility='Collapsed'/>
      </Grid>
      <StackPanel VerticalAlignment='Center'>
        <TextBlock x:Name='Status' Style='{DynamicResource Caption}' Foreground='{DynamicResource TextMuted}'/>
        <TextBlock x:Name='Caller' Style='{DynamicResource Headline}' TextTrimming='CharacterEllipsis'/>
        <TextBlock x:Name='Detail' Style='{DynamicResource Muted}' TextTrimming='CharacterEllipsis'/>
      </StackPanel>
    </DockPanel>
    <TextBlock x:Name='Note' Style='{DynamicResource Muted}' Foreground='{DynamicResource Danger}' TextWrapping='Wrap' Margin='0,10,0,0' Visibility='Collapsed'/>
    <StackPanel x:Name='IncomingPanel' Margin='0,14,0,0'>
      <UniformGrid Columns='2'>
        <Button x:Name='DeclineButton' Style='{DynamicResource DangerOutline}' Margin='0,0,4,0' duet:Design.Glyph='{DynamicResource Icon.HangUp}' Content='Decline' ToolTip='End the call on the phone'/>
        <Button x:Name='AnswerButton' Style='{DynamicResource AccentButton}' Margin='4,0,0,0' duet:Design.Glyph='{DynamicResource Icon.Call}' Content='Answer on phone' ToolTip='The call is answered on the phone, so its sound plays there or on its headset'/>
      </UniformGrid>
      <WrapPanel Margin='0,10,0,0'>
        <Button x:Name='SilenceChip' Style='{DynamicResource Chip}' duet:Design.Glyph='{DynamicResource Icon.VolumeMute}' Content='Silence ringer' ToolTip='Stop the phone ringing and keep the call ringing'/>
        <Button x:Name='ReplyChip' Style='{DynamicResource Chip}' duet:Design.Glyph='{DynamicResource Icon.Message}' Content='Reply with a message' ToolTip='Decline the call and text the caller'/>
      </WrapPanel>
      <TextBlock Style='{DynamicResource Caption}' Foreground='{DynamicResource TextMuted}' TextWrapping='Wrap' Text='Answering hands the call to your phone or its headset. The call&apos;s sound never plays on this PC.'/>
      <StackPanel x:Name='ReplyPanel' Margin='0,12,0,0' Visibility='Collapsed'>
        <TextBlock Style='{DynamicResource Caption}' Foreground='{DynamicResource TextMuted}' Text='Decline and send a message' Margin='0,0,0,6'/>
        <StackPanel x:Name='Presets'/>
        <DockPanel Margin='0,4,0,0'>
          <Button x:Name='SendReply' DockPanel.Dock='Right' Style='{DynamicResource IconAccent}' VerticalAlignment='Bottom' Margin='8,0,0,0' duet:Design.Glyph='{DynamicResource Icon.Send}' AutomationProperties.Name='Decline and send'/>
          <TextBox x:Name='ReplyField' Style='{DynamicResource Field}' Tag='Write a message' MaxLength='500' AcceptsReturn='False' AutomationProperties.Name='Message to the caller'/>
        </DockPanel>
      </StackPanel>
    </StackPanel>
    <WrapPanel x:Name='MissedPanel' Margin='0,14,0,0'>
      <Button x:Name='CallBackButton' Style='{DynamicResource AccentButton}' Margin='0,0,8,0' duet:Design.Glyph='{DynamicResource Icon.Call}' Content='Call back'/>
      <Button x:Name='MessageButton' Style='{DynamicResource Button}' Margin='0,0,8,0' duet:Design.Glyph='{DynamicResource Icon.Message}' Content='Message'/>
      <Button x:Name='DismissButton' Style='{DynamicResource SubtleButton}' Content='Dismiss'/>
    </WrapPanel>
  </StackPanel>
</Border>";

        readonly CallsFeature calls;
        readonly FrameworkElement root;
        readonly Border shell;
        readonly TranslateTransform slide = new TranslateTransform(Slide, 0);
        bool leaving;
        bool pulsing;

        public CallCard(CallsFeature calls)
        {
            this.calls = calls;
            root = Design.Parse(Layout);
            root.LayoutTransform = Design.Zoom;
            shell = (Border)root.FindName("Shell");
            shell.RenderTransform = slide;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            ShowActivated = false;
            ResizeMode = ResizeMode.NoResize;
            SizeToContent = SizeToContent.WidthAndHeight;
            Topmost = true;
            Title = "Duet call";
            Content = root;
            foreach (var reply in QuickReplies)
            {
                var preset = new Button { Style = (Style)Design.Shared["Button"], Content = reply, HorizontalContentAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 4), Tag = reply };
                preset.Click += (s, e) => calls.Reply((string)preset.Tag);
                ((Panel)root.FindName("Presets")).Children.Add(preset);
            }
            Hook("DeclineButton", calls.End);
            Hook("AnswerButton", calls.Answer);
            Hook("SilenceChip", calls.Silence);
            Hook("ReplyChip", ToggleReply);
            Hook("SendReply", SendReply);
            Hook("CallBackButton", () => calls.CallBack(calls.MissedCalls.First()));
            Hook("MessageButton", () => calls.Message(calls.MissedCalls.First()));
            Hook("DismissButton", () => calls.Dismiss(calls.MissedCalls.First()));
            ((TextBox)root.FindName("ReplyField")).KeyDown += (s, e) =>
            {
                if (e.Key == Key.Enter) SendReply();
            };
            KeyDown += (s, e) =>
            {
                if (e.Key == Key.Escape && calls.State != "ringing" && calls.MissedCalls.Count > 0) calls.Dismiss(calls.MissedCalls.First());
            };
            SizeChanged += (s, e) => Place();
            calls.Changed += Render;
            Closed += (s, e) => calls.Changed -= Render;
            Render();
        }

        public void Appear()
        {
            Place();
            Show();
            Place();
            if (!SystemParameters.ClientAreaAnimation) return;
            shell.BeginAnimation(OpacityProperty, Tween(0, 1, DesignTokens.Motion.Normal));
            slide.BeginAnimation(TranslateTransform.XProperty, Tween(Slide, 0, DesignTokens.Motion.Normal));
        }

        public void Leave()
        {
            if (leaving) return;
            leaving = true;
            Pulse(false);
            if (!SystemParameters.ClientAreaAnimation)
            {
                Close();
                return;
            }
            var fade = Tween(1, 0, DesignTokens.Motion.Fast);
            fade.Completed += (s, e) => Close();
            shell.BeginAnimation(OpacityProperty, fade);
            slide.BeginAnimation(TranslateTransform.XProperty, Tween(0, Slide, DesignTokens.Motion.Fast));
        }

        static DoubleAnimationUsingKeyFrames Tween(double from, double to, int milliseconds) => new DoubleAnimationUsingKeyFrames
        {
            Duration = TimeSpan.FromMilliseconds(milliseconds),
            KeyFrames =
            {
                new DiscreteDoubleKeyFrame(from, KeyTime.FromPercent(0)),
                new SplineDoubleKeyFrame(to, KeyTime.FromPercent(1), new KeySpline(DesignTokens.Motion.Easing[0], DesignTokens.Motion.Easing[1], DesignTokens.Motion.Easing[2], DesignTokens.Motion.Easing[3]))
            }
        };

        T Find<T>(string name) where T : class => (T)root.FindName(name);

        void Hook(string name, Action action) => Find<Button>(name).Click += (s, e) => action();

        void Place()
        {
            var area = SystemParameters.WorkArea;
            Left = area.Right - ActualWidth - Gap;
            Top = area.Bottom - ActualHeight - Gap;
        }

        void ToggleReply()
        {
            var panel = Find<FrameworkElement>("ReplyPanel");
            var show = panel.Visibility != Visibility.Visible;
            panel.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            if (!show) return;
            Design.Rise(panel);
            Find<TextBox>("ReplyField").Focus();
        }

        void SendReply()
        {
            var field = Find<TextBox>("ReplyField");
            if (string.IsNullOrWhiteSpace(field.Text)) return;
            calls.Reply(field.Text);
            field.Clear();
        }

        static void Loop(IAnimatable target, DependencyProperty property, double from, double to, TimeSpan begin) =>
            target.BeginAnimation(property, new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(1800)) { BeginTime = begin, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });

        void Pulse(bool on)
        {
            if (on == pulsing) return;
            pulsing = on;
            foreach (var name in new[] { "PulseA", "PulseB" })
            {
                var ring = Find<Ellipse>(name);
                var scale = (ScaleTransform)ring.RenderTransform;
                if (!on || !SystemParameters.ClientAreaAnimation)
                {
                    ring.BeginAnimation(OpacityProperty, null);
                    scale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
                    scale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
                    ring.Opacity = 0;
                    continue;
                }
                var begin = name == "PulseA" ? TimeSpan.Zero : TimeSpan.FromMilliseconds(900);
                Loop(ring, OpacityProperty, 0.6, 0, begin);
                Loop(scale, ScaleTransform.ScaleXProperty, 1, 1.55, begin);
                Loop(scale, ScaleTransform.ScaleYProperty, 1, 1.55, begin);
            }
        }

        void Reveal(string name, bool visible) => Find<FrameworkElement>(name).Visibility = visible ? Visibility.Visible : Visibility.Collapsed;

        void Render()
        {
            if (leaving) return;
            var incoming = calls.State == "ringing";
            var missed = calls.MissedCalls.FirstOrDefault();
            if (!incoming && missed == null) return;
            var title = incoming ? calls.Caller : missed.Title;
            var number = incoming ? calls.Number : missed.Number;
            Find<TextBlock>("Status").Text = incoming ? "Incoming call" : (calls.MissedCalls.Count > 1 ? calls.MissedCalls.Count + " missed calls · latest " : "Missed call · ") + PhoneTimes.Short(missed.Date);
            Find<TextBlock>("Caller").Text = title;
            Find<TextBlock>("Detail").Text = number;
            var known = !string.IsNullOrEmpty(number);
            Reveal("Detail", known && number != title);
            Reveal("ReplyChip", known);
            Reveal("CallBackButton", known);
            Reveal("MessageButton", known);
            var photo = incoming ? calls.Photo : missed.Photo;
            var picture = Find<Ellipse>("Photo");
            picture.Fill = photo == null ? null : new ImageBrush(photo) { Stretch = Stretch.UniformToFill };
            Reveal("Photo", photo != null);
            Find<Path>("Glyph").Visibility = photo == null ? Visibility.Visible : Visibility.Collapsed;
            Find<Path>("Glyph").Data = (Geometry)Design.Shared[incoming ? "Icon.Call" : "Icon.HangUp"];
            Find<Path>("Glyph").SetResourceReference(Shape.StrokeProperty, incoming ? "Positive" : "Danger");
            Reveal("IncomingPanel", incoming);
            Reveal("MissedPanel", !incoming);
            Reveal("SilenceChip", incoming && calls.CanSilence);
            Reveal("ReplyPanel", incoming && Find<FrameworkElement>("ReplyPanel").Visibility == Visibility.Visible);
            Find<Button>("CallBackButton").IsEnabled = calls.Reachable;
            Find<TextBlock>("Note").Text = calls.ControlError;
            Reveal("Note", calls.ControlError != null);
            Pulse(incoming);
            System.Windows.Automation.AutomationProperties.SetName(root, (incoming ? "Incoming call from " : "Missed call from ") + title);
        }
    }
}
