using System.Collections.Generic;

namespace Duet
{
    sealed class RingFeature : Feature
    {
        public RingFeature(PhoneLink link) : base(link)
        {
            link.On("ringState", message =>
            {
                Ringing = message.Bool("ringing");
                Notify();
            });
            link.SessionClosed += () =>
            {
                Ringing = false;
                Notify();
            };
        }

        public bool Ringing { get; private set; }

        public override string Title => "Find my phone";
        public override bool Active => Ringing;
        public override string Status => !Link.IsConnected ? null : Ringing ? "Your phone is ringing at full volume." : "Ring your phone at full volume, even when it's on silent.";

        public override IEnumerable<FeatureAction> TrayItems()
        {
            if (!Link.IsConnected) yield break;
            yield return new FeatureAction(Ringing ? "Stop ringing" : "Ring phone", Ring);
        }

        public void Ring()
        {
            if (!Link.IsConnected) return;
            Ringing = !Ringing;
            Link.Send(Json.Message(Ringing ? "ring" : "stopRing"));
            Notify();
        }
    }
}
