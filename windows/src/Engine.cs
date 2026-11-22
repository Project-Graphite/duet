using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;

namespace Duet
{
    static class Engine
    {
        public const string ScrcpyVersion = "5.0.1";
        public const string AppPackage = "com.projectgraphite.duet";

        static readonly string Dir = Path.Combine(Log.DataDir, "engine", "scrcpy-" + ScrcpyVersion);
        public static readonly string AdbPath = Path.Combine(Dir, "adb.exe");
        public static readonly string ScrcpyPath = Path.Combine(Dir, "scrcpy.exe");
        static readonly object Gate = new object();

        public static void Ensure()
        {
            lock (Gate)
            {
                if (File.Exists(ScrcpyPath) && File.Exists(Path.Combine(Dir, "scrcpy-server")) && File.Exists(AdbPath)) return;
                var staging = Dir + ".staging";
                if (Directory.Exists(staging)) Directory.Delete(staging, true);
                Directory.CreateDirectory(staging);
                using (var resource = Assembly.GetExecutingAssembly().GetManifestResourceStream("scrcpy.zip"))
                using (var zip = new ZipArchive(resource, ZipArchiveMode.Read))
                {
                    foreach (var entry in zip.Entries.Where(e => !string.IsNullOrEmpty(e.Name)))
                    {
                        var relative = string.Join("\\", entry.FullName.Split('/').Skip(1));
                        var target = Path.Combine(staging, relative);
                        Directory.CreateDirectory(Path.GetDirectoryName(target));
                        entry.ExtractToFile(target, true);
                    }
                }
                if (Directory.Exists(Dir)) Directory.Delete(Dir, true);
                Directory.Move(staging, Dir);
            }
        }

        public static string RunAdb(string arguments, int timeoutMs)
        {
            Ensure();
            using (var process = Process.Start(new ProcessStartInfo(AdbPath, arguments)
            {
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                WorkingDirectory = Dir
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

        public static void GrantSecureSettings(string serial) =>
            RunAdb("-s " + serial + " shell pm grant " + AppPackage + " android.permission.WRITE_SECURE_SETTINGS", 10000);
    }
}
