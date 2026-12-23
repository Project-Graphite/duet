using System.Diagnostics;
using System.Reflection;

namespace Duet
{
    static class AppInfo
    {
        public const string ReleasesUrl = "https://github.com/Project-Graphite/duet/releases/latest";
        public const string RelayGuideUrl = "https://github.com/Project-Graphite/duet/tree/main/relay#readme";

        public static string ExePath => Process.GetCurrentProcess().MainModule.FileName;

        public static string Version => Assembly.GetExecutingAssembly().GetName().Version.ToString(3);
    }
}
