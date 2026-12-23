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
                var error = message.Str("error");
                if (error != null) ReportError("Your phone didn't ring", error == "blocked" ? "Android kept its alarm volume down. Open Duet on the phone and try again." : "The phone has no alarm sound it can play.");
                else if (Ringing) ClearResult();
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
        public bool WindowShown { get; private set; }

        public override string Title => "Find & lock";
        public override string Glyph => "Locate";
        public override bool Active => Ringing || PcRinging;
        public override int Unread => PcRinging ? 1 : 0;
        public override string Status => PcRinging ? "This PC is ringing" : !Link.IsConnected ? null : Ringing ? "Ringing the phone" : "Ready";

        public override IEnumerable<FeatureAction> TrayItems()
        {
            if (PcRinging) yield return new FeatureAction("Stop ringing this PC", StopRingPc);
            if (PageAction != null) yield return PageAction;
        }

        public FeatureAction PageAction => Link.IsConnected ? new FeatureAction(Ringing ? "Stop ringing" : "Ring phone", Ring) : null;

        public override IEnumerable<PageSection> CreateSections()
        {
            yield return new PageSection(null, new RingBanner(Link, this));
        }

        public override IEnumerable<FeedItem> Feed()
        {
            if (PcRinging) yield return new FeedItem { Key = "ring pc", Now = true, Time = DateTime.Now, Title = Link.Phone?.Name + " is ringing this PC", Kind = "Someone is looking for this PC", Glyph = Glyph, Actions = new[] { new FeatureAction("Stop ringing", StopRingPc) }, Open = RequestOpen };
            if (Ringing) yield return new FeedItem { Key = "ring phone", Now = true, Time = DateTime.Now, Title = "Ringing " + Link.Phone?.Name, Kind = "It rings even when it is silenced", Glyph = Glyph, Actions = new[] { new FeatureAction("Stop ringing", Ring) }, Open = RequestOpen };
        }

        public override FeatureAction Quick => new FeatureAction("Ring phone", Ring);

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
            WindowShown = Popups.Allows(Link.Settings, PopupKind.Ringing);
            if (!NativeMedia.Headless)
            {
                if (File.Exists(Alarm))
                {
                    player = new SoundPlayer(Alarm);
                    player.PlayLooping();
                }
                else Log.Write("ring this PC: " + Alarm + " is missing, ringing silently");
                if (WindowShown)
                {
                    window = new RingWindow(Link.Phone?.Name ?? "Your phone", StopRingPc);
                    window.Show();
                }
            }
            SendPcState();
            Notify();
        }

        public void StopRingPc()
        {
            if (!PcRinging) return;
            PcRinging = false;
            WindowShown = false;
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
