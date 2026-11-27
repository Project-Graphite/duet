using System;
using System.Collections.Generic;
using System.IO;
using System.Media;
using System.Windows;
using System.Windows.Threading;

namespace Duet
{
    sealed class RingFeature : Feature
    {
        static readonly string Alarm = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Media", "Alarm01.wav");

        readonly DispatcherTimer limit = new DispatcherTimer { Interval = TimeSpan.FromSeconds(60) };
        SoundPlayer player;
        Window window;

        public RingFeature(PhoneLink link) : base(link)
        {
            link.On("ringState", message =>
            {
                Ringing = message.Bool("ringing");
                Notify();
            });
            link.On("ringPc", message => RingPc());
            link.On("stopRingPc", message => StopRingPc());
            link.Connected += SendPcState;
            link.SessionClosed += () =>
            {
                Ringing = false;
                Notify();
            };
            limit.Tick += (s, e) => StopRingPc();
        }

        public bool Ringing { get; private set; }
        public bool PcRinging { get; private set; }

        public override string Title => "Find my device";
        public override bool Active => Ringing || PcRinging;
        public override string Status => PcRinging ? "This PC is ringing" : !Link.IsConnected ? null : Ringing ? "Ringing the phone" : "Ready";

        public override IEnumerable<FeatureAction> TrayItems()
        {
            if (PcRinging) yield return new FeatureAction("Stop ringing this PC", StopRingPc);
            if (!Link.IsConnected) yield break;
            yield return new FeatureAction(Ringing ? "Stop ringing" : "Ring phone", Ring);
        }

        public override FrameworkElement CreateView() => new RingView(Link, this);

        public void Ring()
        {
            if (!Link.IsConnected) return;
            Ringing = !Ringing;
            Link.Send(Json.Message(Ringing ? "ring" : "stopRing"));
            Notify();
        }

        void SendPcState() => Link.Send(Json.Message("pcRingState", "ringing", PcRinging));

        void RingPc()
        {
            if (PcRinging) return;
            PcRinging = true;
            limit.Start();
            if (!NativeMedia.Headless)
            {
                if (File.Exists(Alarm))
                {
                    player = new SoundPlayer(Alarm);
                    player.PlayLooping();
                }
                else Log.Write("ring this PC: " + Alarm + " is missing, ringing silently");
                window = new RingWindow(Link.Phone?.Name ?? "Your phone", StopRingPc);
                window.Show();
            }
            SendPcState();
            Notify();
        }

        public void StopRingPc()
        {
            if (!PcRinging) return;
            PcRinging = false;
            limit.Stop();
            player?.Stop();
            player?.Dispose();
            player = null;
            var closing = window;
            window = null;
            closing?.Close();
            SendPcState();
            Notify();
        }

        public override void Shutdown() => StopRingPc();
    }
}
