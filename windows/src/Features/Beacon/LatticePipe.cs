using System.Collections.Generic;
using System.Threading.Tasks;

namespace Duet
{
    sealed class LatticePipe : LocalPipe
    {
        LatticePipe(string[] endpoint) : base("LAT1", endpoint) { }

        public static string Home => HomeOf("LATTICE_DATA", "Lattice");

        public static LatticePipe Find() => Endpoint(Home) is string[] endpoint ? new LatticePipe(endpoint) : null;

        public Task<Dictionary<string, object>> Say(string id, string text) =>
            Ask(new Dictionary<string, object> { ["op"] = "say", ["id"] = id, ["text"] = text });

        public Task<Dictionary<string, object>> Interrupt(string id) =>
            Ask(new Dictionary<string, object> { ["op"] = "interrupt", ["id"] = id });

        public Task<Dictionary<string, object>> Show(string id) =>
            Ask(new Dictionary<string, object> { ["op"] = "open", ["id"] = id, ["resume"] = false });

        public Task<Dictionary<string, object>> Continue(string id, string text) =>
            Ask(new Dictionary<string, object> { ["op"] = "open", ["id"] = id, ["resume"] = true, ["text"] = text, ["quiet"] = true });

        public Task<Dictionary<string, object>> Start(string agent, string folder, string text) =>
            Ask(new Dictionary<string, object> { ["op"] = "start", ["agent"] = agent, ["folder"] = folder, ["text"] = text, ["quiet"] = true });
    }
}
