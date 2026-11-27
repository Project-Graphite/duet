using System.Collections.Generic;

namespace Duet
{
    sealed class PhoneGrants
    {
        public readonly bool ProjectMedia;
        public readonly bool Overlay;
        public readonly bool SecureSettings;
        public readonly bool Accessibility;
        public readonly bool LegacyWireless;
        public readonly bool? InstallUpdates;

        public PhoneGrants(Dictionary<string, object> message)
        {
            ProjectMedia = message.Bool("projectMedia");
            Overlay = message.Bool("overlay");
            SecureSettings = message.Bool("secureSettings");
            Accessibility = message.Bool("accessibility");
            LegacyWireless = message.Bool("legacyWireless");
            InstallUpdates = message.ContainsKey("installUpdates") ? message.Bool("installUpdates") : (bool?)null;
        }

        public bool Complete => ProjectMedia && Overlay && SecureSettings;
    }
}
