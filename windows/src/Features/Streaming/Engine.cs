using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Duet
{
    static class Engine
    {
        public const string ScrcpyVersion = "5.0.1";
        public const string AppPackage = "com.projectgraphite.duet";
        public const string AdbServerPortVariable = "ANDROID_ADB_SERVER_PORT";
        public const string AdbServerPort = "5038";

        static readonly string Dir = Path.Combine(Path.GetDirectoryName(typeof(Engine).Assembly.Location), "engine");
        public static readonly string AdbPath = Path.Combine(Dir, "adb.exe");
        public static readonly string ScrcpyPath = Path.Combine(Dir, "scrcpy.exe");

        public static string RunAdb(string arguments, int timeoutMs)
        {
            using (var process = Process.Start(new ProcessStartInfo(AdbPath, arguments)
            {
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                WorkingDirectory = Dir,
                EnvironmentVariables = { [AdbServerPortVariable] = AdbServerPort }
            }))
            {
                var output = process.StandardOutput.ReadToEndAsync();
                var errors = process.StandardError.ReadToEndAsync();
                if (!process.WaitForExit(timeoutMs))
                {
                    process.Kill();
                    Log.Write("adb " + arguments + ": timed out");
                    return "";
                }
                var text = (output.Result + errors.Result).Trim();
                Log.Write("adb " + arguments + ": " + text.Replace("\r", "").Replace("\n", " | "));
                return text;
            }
        }

        public static void StopAdbServer()
        {
            if (Process.GetProcessesByName("adb").Any(p => string.Equals(ProcessPath(p), AdbPath, System.StringComparison.OrdinalIgnoreCase))) RunAdb("kill-server", 5000);
        }

        static string ProcessPath(Process process)
        {
            try
            {
                return process.MainModule.FileName;
            }
            catch (System.ComponentModel.Win32Exception)
            {
                return null;
            }
        }

        public static string UsbSerial(string model)
        {
            var adbModel = "model:" + Regex.Replace(model ?? "", "[^A-Za-z0-9]", "_");
            return RunAdb("devices -l", 5000).Split('\n')
                .Select(line => Regex.Split(line.Trim(), @"\s+"))
                .Where(parts => parts.Length > 2 && parts[1] == "device" && parts.Contains(adbModel)
                    && (parts.Any(p => p.StartsWith("usb:")) || !(parts[0].Contains(":") || parts[0].TrimEnd('.').EndsWith("._tcp"))))
                .Select(parts => parts[0])
                .FirstOrDefault();
        }

        public static string ConnectedSerial(string target)
        {
            var reply = RunAdb("connect " + target, 10000);
            if (!reply.Contains("connected to")) return null;
            var state = RunAdb("-s " + target + " get-state", 5000);
            return state == "device" ? target : null;
        }

        public static string[] MdnsTargets(string host) =>
            Regex.Matches(RunAdb("mdns services", 8000), @"_adb-tls-connect\._tcp\.?\s+(\d+\.\d+\.\d+\.\d+:\d+)")
                .Cast<Match>().Select(m => m.Groups[1].Value).Where(t => t.StartsWith(host + ":")).ToArray();

        public static bool Pair(string target, string code) => RunAdb("pair " + target + " " + code, 20000).Contains("Successfully paired");

        public static bool GrantSecureSettings(string serial) =>
            RunAdb("-s " + serial + " shell \"pm grant " + AppPackage + " android.permission.WRITE_SECURE_SETTINGS && echo granted\"", 10000) == "granted";
    }
}
