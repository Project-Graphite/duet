using System.Collections.Generic;

namespace Duet
{
    sealed class BatteryFeature : Feature
    {
        bool batteryWarned;

        public BatteryFeature(PhoneLink link) : base(link)
        {
            link.On("battery", OnBattery);
            link.SessionClosed += () =>
            {
                Level = null;
                Notify();
            };
        }

        public int? Level { get; private set; }
        public bool Charging { get; private set; }

        public override string Status => Level == null ? null : Level + "% battery" + (Charging ? ", charging" : "");

        void OnBattery(Dictionary<string, object> message)
        {
            Level = message.Int("level");
            Charging = message.Bool("charging");
            if (Charging || Level > 20) batteryWarned = false;
            else if (Level <= 15 && !batteryWarned)
            {
                batteryWarned = true;
                ShowToast(PopupKind.Phone, Link.Phone.Name + " battery is low", Level + "% left.");
            }
            Notify();
        }
    }
}
