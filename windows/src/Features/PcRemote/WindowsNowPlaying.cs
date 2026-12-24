using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Media.Imaging;
using Windows.Foundation.Metadata;
using Windows.Media.Control;
using Windows.Storage.Streams;

namespace Duet
{
    sealed class WindowsNowPlaying : INowPlaying
    {
        const int ArtPixels = 256;
        readonly Action<Action> onUi;
        GlobalSystemMediaTransportControlsSessionManager manager;
        GlobalSystemMediaTransportControlsSession session;
        Action<PcTrack> changed;
        int reads;

        public WindowsNowPlaying(Action<Action> onUi)
        {
            this.onUi = onUi;
        }

        public async void Watch(Action<PcTrack> handler)
        {
            if (!ApiInformation.IsTypePresent("Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager")) return;
            changed = handler;
            try
            {
                manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
            }
            catch (Exception error) when (error is COMException || error is UnauthorizedAccessException)
            {
                Log.Write("PC now playing: " + Log.Describe(error));
                return;
            }
            manager.CurrentSessionChanged += (s, e) => onUi(Follow);
            Follow();
        }

        void Follow()
        {
            if (session != null)
            {
                session.MediaPropertiesChanged -= OnDetails;
                session.PlaybackInfoChanged -= OnPlayback;
            }
            session = manager.GetCurrentSession();
            if (session != null)
            {
                session.MediaPropertiesChanged += OnDetails;
                session.PlaybackInfoChanged += OnPlayback;
            }
            Read();
        }

        void OnDetails(GlobalSystemMediaTransportControlsSession sender, MediaPropertiesChangedEventArgs e) => onUi(Read);

        void OnPlayback(GlobalSystemMediaTransportControlsSession sender, PlaybackInfoChangedEventArgs e) => onUi(Read);

        async void Read()
        {
            var read = ++reads;
            PcTrack track = null;
            if (session != null)
            {
                try
                {
                    var playing = session.GetPlaybackInfo().PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
                    var details = await session.TryGetMediaPropertiesAsync();
                    track = new PcTrack { Title = details.Title, Artist = details.Artist, Playing = playing, Art = await Art(details.Thumbnail) };
                }
                catch (Exception error) when (error is COMException || error is UnauthorizedAccessException)
                {
                    Log.Write("PC now playing: " + Log.Describe(error));
                }
            }
            if (read == reads) changed(track);
        }

        static async Task<string> Art(IRandomAccessStreamReference thumbnail)
        {
            if (thumbnail == null) return null;
            try
            {
                var original = new MemoryStream();
                using (var stream = (await thumbnail.OpenReadAsync()).AsStreamForRead()) await stream.CopyToAsync(original);
                var encoder = new JpegBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create((BitmapSource)await Images.Decode(original.ToArray(), ArtPixels)));
                var small = new MemoryStream();
                encoder.Save(small);
                return Convert.ToBase64String(small.ToArray());
            }
            catch (Exception error) when (Images.Unreadable(error))
            {
                Log.Write("PC now playing art: " + Log.Describe(error));
                return null;
            }
        }
    }
}
