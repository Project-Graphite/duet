using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace Duet
{
    sealed class BeaconPipe : LocalPipe
    {
        const string Hook = "beacon-hook.exe";

        readonly int version;

        BeaconPipe(string[] endpoint) : base("BCC1", endpoint) => version = endpoint.Length > 2 && int.TryParse(endpoint[2], out var given) ? given : 1;

        public static string Home => HomeOf("BEACON_HOME", "Beacon");

        static bool Installed
        {
            get
            {
                var bin = new DirectoryInfo(Path.Combine(Home, "bin"));
                return bin.Exists && bin.EnumerateDirectories().Prepend(bin).Any(folder => File.Exists(Path.Combine(folder.FullName, Hook)));
            }
        }

        public static string Problem(BeaconPipe pipe) => pipe?.version > 1 ? "needs-update" : pipe?.Running == true ? null : Installed ? "not-running" : "not-installed";

        public static BeaconPipe Find() => Endpoint(Home) is string[] endpoint ? new BeaconPipe(endpoint) : null;

        public Task<Dictionary<string, object>> Decide(long id, Dictionary<string, object> decision) =>
            Ask(new Dictionary<string, object> { ["op"] = "decide", ["id"] = id, ["decision"] = decision });

        public Task<Dictionary<string, object>> QueuePrompt(string sessionId, string text) =>
            Ask(new Dictionary<string, object> { ["op"] = "queue_prompt", ["session_id"] = sessionId, ["text"] = text });

        public Task<Dictionary<string, object>> Acknowledge(string sessionId) =>
            Ask(new Dictionary<string, object> { ["op"] = "acknowledge", ["session_id"] = sessionId });

        public Task<Dictionary<string, object>> Detail(string sessionId) =>
            Ask(new Dictionary<string, object> { ["op"] = "detail", ["session_id"] = sessionId });
    }
}
