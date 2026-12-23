using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;

namespace Duet
{
    static class AgentLauncher
    {
        static readonly string Profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

        public static Func<ProcessStartInfo, bool> Launch { get; set; } = start =>
        {
            using (Process.Start(start)) return true;
        };

        public static string[] Agents => new[] { "claude", "codex" }.Where(agent => Find(agent) != null).ToArray();

        public static string Find(string agent) => agent != "claude" && agent != "codex" ? null
            : new[] { Path.Combine(Profile, agent == "claude" ? @".local\bin\claude.exe" : @".codex\bin\codex.exe") }
                .Concat((Environment.GetEnvironmentVariable("PATH") ?? "").Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries).Select(folder => folder.Trim().TrimEnd('\\') + "\\" + agent + ".exe"))
                .Concat(agent == "codex" ? FromEditor() : new string[0])
                .FirstOrDefault(File.Exists);

        static IEnumerable<string> FromEditor()
        {
            var extensions = new DirectoryInfo(Path.Combine(Profile, @".vscode\extensions"));
            return !extensions.Exists ? new string[0] : extensions.GetDirectories("openai.chatgpt-*").OrderByDescending(folder => folder.LastWriteTimeUtc).Select(folder => Path.Combine(folder.FullName, @"bin\windows-x86_64\codex.exe"));
        }

        public static void Start(string agent, string folder, string text) => Run(agent, folder, null, "-- " + Quote(text));

        public static void Continue(string agent, string folder, string session, string transcript, string text) =>
            Run(agent, folder, transcript, (agent == "claude" ? "--resume " : "resume ") + Quote(session) + " -- " + Quote(text));

        static void Run(string agent, string folder, string transcript, string arguments)
        {
            var start = new ProcessStartInfo(Find(agent) ?? throw new FileNotFoundException(agent), arguments) { WorkingDirectory = folder, UseShellExecute = false };
            var home = HomeOf(agent, transcript);
            if (home != null) start.EnvironmentVariables[agent == "claude" ? "CLAUDE_CONFIG_DIR" : "CODEX_HOME"] = home;
            Launch(start);
        }

        static string HomeOf(string agent, string transcript)
        {
            if (transcript == null) return null;
            for (var folder = Directory.GetParent(transcript); folder != null; folder = folder.Parent)
                if (folder.Name.Equals(agent == "claude" ? "projects" : "sessions", StringComparison.OrdinalIgnoreCase))
                    return folder.Parent == null || folder.Parent.FullName.Equals(Path.Combine(Profile, "." + agent), StringComparison.OrdinalIgnoreCase) ? null : folder.Parent.FullName;
            return null;
        }

        public static string Quote(string argument)
        {
            var quoted = new StringBuilder("\"");
            var slashes = 0;
            foreach (var letter in argument)
            {
                if (letter == '\\') slashes++;
                else
                {
                    if (letter == '"') quoted.Append('\\', slashes + 1);
                    slashes = 0;
                }
                quoted.Append(letter);
            }
            return quoted.Append('\\', slashes).Append('"').ToString();
        }
    }
}
