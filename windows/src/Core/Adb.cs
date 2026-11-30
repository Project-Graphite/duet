using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace Duet
{
    static class Adb
    {
        public const string AppPackage = "com.projectgraphite.duet";
        public const string ServerPortVariable = "ANDROID_ADB_SERVER_PORT";
        public const string ServerPort = "5038";

        public static string EngineDir = Path.Combine(Path.GetDirectoryName(typeof(Adb).Assembly.Location), "engine");
        static string AdbPath => Path.Combine(EngineDir, "adb.exe");
        static readonly Regex SafeSerial = new Regex(@"^[A-Za-z0-9._:\-\[\]]{1,128}$");

        static ProcessStartInfo Start(string arguments, bool redirect) => Pinned(new ProcessStartInfo(AdbPath, arguments)
        {
            CreateNoWindow = true,
            UseShellExecute = false,
            RedirectStandardOutput = redirect,
            RedirectStandardError = redirect,
            StandardOutputEncoding = redirect ? Encoding.UTF8 : null,
            WorkingDirectory = EngineDir
        });

        public static ProcessStartInfo Pinned(ProcessStartInfo info)
        {
            var variables = info.EnvironmentVariables;
            variables.Remove("ADB_SERVER_SOCKET");
            variables[ServerPortVariable] = ServerPort;
            variables["ADB"] = AdbPath;
            variables["ADB_MDNS_AUTO_CONNECT"] = "none";
            return info;
        }

        public static string Run(string arguments, int timeoutMs)
        {
            using (var process = Process.Start(Start(arguments, true)))
            {
                var output = process.StandardOutput.ReadToEndAsync();
                var errors = process.StandardError.ReadToEndAsync();
                if (!process.WaitForExit(timeoutMs))
                {
                    try
                    {
                        process.Kill();
                    }
                    catch (Exception error) when ((error is InvalidOperationException || error is Win32Exception) && process.HasExited)
                    {
                        Log.Write(Shown(arguments, "exited while being stopped"));
                    }
                    Log.Write(Shown(arguments, "timed out"));
                    return "timed out";
                }
                if (!Task.WaitAll(new Task[] { output, errors }, 3000))
                {
                    Log.Write(Shown(arguments, "exited but its output stayed open"));
                    return "output stayed open";
                }
                var text = (output.Result + errors.Result).Trim();
                Log.Write(Shown(arguments, "exit " + process.ExitCode + (arguments.StartsWith("devices") ? ", " + (text.Split('\n').Length - 1) + " devices" : text.Length == 0 ? "" : ", " + text.Replace("\r", "").Replace("\n", " | "))));
                return text;
            }
        }

        static string Shown(string arguments, string outcome)
        {
            var line = "adb " + arguments + ": " + outcome;
            var serial = Regex.Match(arguments, @"^-s (\S+)").Groups[1].Value;
            return serial.Length == 0 ? line : line.Replace(serial, Log.Masked(serial));
        }

        public static void StopServer()
        {
            var running = Process.GetProcessesByName("adb");
            try
            {
                if (running.Any(process => string.Equals(ProcessPath(process), AdbPath, StringComparison.OrdinalIgnoreCase))) Process.Start(Start("kill-server", false)).Dispose();
            }
            finally
            {
                foreach (var process in running) process.Dispose();
            }
        }

        static string ProcessPath(Process process)
        {
            try
            {
                return process.MainModule.FileName;
            }
            catch (Exception error) when (error is Win32Exception || error is InvalidOperationException)
            {
                return null;
            }
        }

        public static string[][] AllDevices() => Run("devices -l", 5000).Split('\n')
            .Select(line => Regex.Split(line.Trim(), @"\s+"))
            .Where(parts => parts.Length >= 2 && SafeSerial.IsMatch(parts[0]) && parts[0] != "List")
            .ToArray();

        public static string DeviceState(string serial) => AllDevices().FirstOrDefault(device => device[0] == serial)?[1];

        public static string[][] UsbDevices() => Run("devices -l", 5000).Split('\n')
            .Select(line => Regex.Split(line.Trim(), @"\s+"))
            .Where(parts => parts.Length > 2 && SafeSerial.IsMatch(parts[0]) && (parts.Any(p => p.StartsWith("usb:")) || !(parts[0].Contains(":") || parts[0].TrimEnd('.').EndsWith("._tcp"))))
            .ToArray();

        public static string[] PhoneSerials(string[][] devices, string model) =>
            devices.Where(device => device[1] == "device" && device.Contains("model:" + Regex.Replace(model ?? "", "[^A-Za-z0-9]", "_"))).Select(device => device[0]).ToArray();
    }
}
