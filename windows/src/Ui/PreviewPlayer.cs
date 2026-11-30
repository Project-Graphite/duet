using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace Duet
{
    sealed class PreviewPlayer : DockPanel
    {
        readonly MediaElement media;
        readonly DispatcherTimer timer;
        readonly Button play = PreviewPane.Button("Play");
        readonly Slider seek = new Slider { IsEnabled = false, Margin = new Thickness(0, 0, 0, 8) };
        readonly Slider volume = new Slider { Maximum = 1, Value = .7, Width = 96, VerticalAlignment = VerticalAlignment.Center };
        readonly TextBlock time = new TextBlock { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 0, 0) };
        bool ready;
        bool playing;
        bool updating;
        bool closed;
        bool started;
        readonly Image cover = new Image { Stretch = Stretch.Uniform, MaxWidth = 512, MaxHeight = 512, Visibility = Visibility.Collapsed, IsHitTestVisible = false };

        public PreviewPlayer(string path, Action failed, Action expand, Task<ImageSource> poster)
        {
            play.IsEnabled = false;
            volume.IsEnabled = false;
            seek.SetResourceReference(StyleProperty, "Seek");
            volume.SetResourceReference(StyleProperty, "Seek");
            time.SetResourceReference(StyleProperty, "Muted");
            AutomationProperties.SetName(seek, "Seek");
            AutomationProperties.SetName(volume, "Volume");
            var buttons = new DockPanel();
            SetDock(play, Dock.Left);
            SetDock(volume, Dock.Right);
            buttons.Children.Add(play);
            buttons.Children.Add(volume);
            buttons.Children.Add(time);
            var controls = new StackPanel();
            controls.Children.Add(seek);
            controls.Children.Add(buttons);
            SetDock(controls, Dock.Bottom);
            Children.Add(controls);
            var stage = new Grid { Background = Brushes.Black };
            stage.MouseLeftButtonDown += (s, e) =>
            {
                if (e.ClickCount == 2) expand();
            };
            Children.Add(stage);
            if (NativeMedia.Headless)
            {
                stage.Children.Add(cover);
                ShowPoster(poster);
                return;
            }
            media = new MediaElement
            {
                LoadedBehavior = MediaState.Manual, UnloadedBehavior = MediaState.Close, Volume = 0
            };
            timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
            timer.Tick += (s, e) => UpdatePosition();
            play.Click += (s, e) =>
            {
                if (!ready) return;
                if (playing) Pause();
                else
                {
                    started = true;
                    cover.Visibility = Visibility.Collapsed;
                    if (seek.IsEnabled && media.Position.TotalSeconds >= seek.Maximum) media.Position = TimeSpan.Zero;
                    media.Volume = volume.Value;
                    media.Play();
                    playing = true;
                    play.Content = "Pause";
                    timer.Start();
                }
            };
            seek.ValueChanged += (s, e) =>
            {
                if (updating || !ready || !seek.IsEnabled) return;
                media.Position = TimeSpan.FromSeconds(seek.Value);
                UpdateTime();
            };
            volume.ValueChanged += (s, e) =>
            {
                if (playing) media.Volume = volume.Value;
            };
            media.MediaOpened += (s, e) =>
            {
                if (closed) return;
                media.Pause();
                ready = play.IsEnabled = volume.IsEnabled = true;
                seek.IsEnabled = media.NaturalDuration.HasTimeSpan;
                if (seek.IsEnabled) seek.Maximum = media.NaturalDuration.TimeSpan.TotalSeconds;
                UpdatePosition();
            };
            media.MediaEnded += (s, e) =>
            {
                if (closed) return;
                Pause();
                media.Position = TimeSpan.Zero;
                UpdatePosition();
            };
            media.MediaFailed += (s, e) =>
            {
                if (closed) return;
                Close();
                failed();
            };
            stage.Children.Add(media);
            stage.Children.Add(cover);
            ShowPoster(poster);
            media.Source = new Uri(path, UriKind.Absolute);
            media.Pause();
        }

        async void ShowPoster(Task<ImageSource> poster)
        {
            if (poster == null) return;
            try
            {
                var image = await poster;
                if (closed || started) return;
                cover.Source = image;
                cover.Visibility = Visibility.Visible;
            }
            catch (Exception error)
            {
                Log.Write("preview poster: " + Log.Describe(error));
            }
        }

        static string Clock(TimeSpan span) => span.TotalHours >= 1 ? (int)span.TotalHours + span.ToString(@"\:mm\:ss") : span.ToString(@"m\:ss");

        void UpdateTime() => time.Text = Clock(TimeSpan.FromSeconds(seek.Value)) + (seek.IsEnabled ? " / " + Clock(TimeSpan.FromSeconds(seek.Maximum)) : "");

        void UpdatePosition()
        {
            updating = true;
            seek.Value = media.Position.TotalSeconds;
            updating = false;
            UpdateTime();
        }

        void Pause()
        {
            media.Pause();
            playing = false;
            play.Content = "Play";
            timer.Stop();
        }

        public void Close()
        {
            if (closed) return;
            closed = true;
            timer?.Stop();
            media?.Close();
            if (media != null) media.Source = null;
            ready = play.IsEnabled = seek.IsEnabled = volume.IsEnabled = false;
        }
    }
}
