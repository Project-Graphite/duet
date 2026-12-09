using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Duet
{
    static class Diagnostics
    {
        static readonly string[] Trouble = { "error", "fail", "refus", "timed out", "timeout", "exception", "denied", "could not", "couldn't" };

        static string[] LogLines()
        {
            var path = Path.Combine(Log.LogsDir, "duet.log");
            if (!File.Exists(path)) return new string[0];
            try
            {
                using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    var length = (int)Math.Min(stream.Length, 64 * 1024);
                    stream.Seek(-length, SeekOrigin.End);
                    var bytes = new byte[length];
                    for (var read = 0; read < length;)
                    {
                        var count = stream.Read(bytes, read, length - read);
                        if (count == 0) break;
                        read += count;
                    }
                    return Encoding.UTF8.GetString(bytes).Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries).Skip(length == stream.Length ? 0 : 1).ToArray();
                }
            }
            catch (IOException error)
            {
                return new[] { "duet.log unavailable: " + Log.Describe(error) };
            }
        }

        public static string Report(PhoneLink link)
        {
            var lines = LogLines();
            var errors = lines.Where(line => Trouble.Any(word => line.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0)).Reverse().Take(5).Reverse().ToArray();
            return string.Join(Environment.NewLine, new[]
            {
                "Duet " + AppInfo.Version + (link.PhoneAppVersion == null ? "" : ", phone app " + link.PhoneAppVersion),
                "Windows " + Environment.OSVersion.Version + (Environment.Is64BitOperatingSystem ? " x64" : " x86"),
                "Android " + (link.AndroidVersion ?? "unknown"),
                "State: " + link.State + " (" + LinkText.State(link) + ")",
                "Route: " + (link.Route?.ToString() ?? "none") + ", connect over " + link.Settings.ConnectOver + (link.Settings.Away ? ", away mode on" : ""),
                "Failure: " + (link.Failure ?? "none"),
                "Problem: " + (link.ConnectionProblem ?? "none"),
                "",
                "Last errors:",
                errors.Length == 0 ? "none" : string.Join(Environment.NewLine, errors),
                "",
                "duet.log (last " + Math.Min(lines.Length, 40) + " lines):",
                string.Join(Environment.NewLine, lines.Skip(Math.Max(0, lines.Length - 40)))
            });
        }

        public static void Wire(Button button, PhoneLink link)
        {
            var label = button.Content;
            var reset = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
            reset.Tick += (s, e) =>
            {
                reset.Stop();
                button.Content = label;
                Design.Settle(button);
            };
            button.Click += (s, e) =>
            {
                try
                {
                    Clipboard.SetText(Report(link));
                    button.Content = "Copied";
                }
                catch (COMException)
                {
                    button.Content = "Couldn't copy";
                }
                Design.Settle(button);
                reset.Stop();
                reset.Start();
            };
        }

        public static void OpenLogs()
        {
            Directory.CreateDirectory(Log.LogsDir);
            Process.Start("explorer.exe", "\"" + Log.LogsDir + "\"");
        }
    }
}
