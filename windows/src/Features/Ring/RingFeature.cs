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

        public override IEnumerable<TrayItem> TrayItems()
        {
            yield return new TrayItem(Ringing ? "Stop ringing" : "Ring phone", Ring);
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
