using System.Collections.Generic;
using System.Linq;

namespace Duet
{
    partial class Settings
    {
        public bool? BeaconEnabled;
        public List<string> BeaconFolders;
        public List<string> Mods;
    }

    static class ModsHandover
    {
        const string Agents = "agents";

        public static readonly Dictionary<string, object> NoAgents = Json.Message("beacon", "available", false, "reason", "off");

        static bool HadAgents(Settings settings) => settings.BeaconEnabled == true && (!settings.FeaturesOnly || settings.FeaturesSelected.Contains(Agents));

        public static object[] Had(Settings settings)
        {
            var had = (settings.Mods ?? new List<string>()).Select(mod => (object)new { mod, personal = true });
            return (HadAgents(settings) ? had.Append(new { mod = Agents, name = "Agents", settings = new { finished = true }, carried = new { folders = settings.BeaconFolders } }) : had).ToArray();
        }

        public static void Taken(Settings settings, IEnumerable<string> taken)
        {
            if (settings.BeaconEnabled == null && settings.Mods == null) return;
            if ((settings.Mods ?? new List<string>()).Concat(HadAgents(settings) ? new[] { Agents } : new string[0]).Except(taken).Any()) return;
            settings.BeaconEnabled = null;
            settings.BeaconFolders = null;
            settings.Mods = null;
            settings.Save();
        }
    }
}