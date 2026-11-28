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
        public readonly bool? DndAccess;
        public readonly bool? AllFiles;

        public PhoneGrants(Dictionary<string, object> message)
        {
            ProjectMedia = message.Bool("projectMedia");
            Overlay = message.Bool("overlay");
            SecureSettings = message.Bool("secureSettings");
            Accessibility = message.Bool("accessibility");
            LegacyWireless = message.Bool("legacyWireless");
            InstallUpdates = message.ContainsKey("installUpdates") ? message.Bool("installUpdates") : (bool?)null;
            DndAccess = message.ContainsKey("dndAccess") ? message.Bool("dndAccess") : (bool?)null;
            AllFiles = message.ContainsKey("allFiles") ? message.Bool("allFiles") : (bool?)null;
        }

        public bool Complete => ProjectMedia && Overlay && SecureSettings;
    }
}
