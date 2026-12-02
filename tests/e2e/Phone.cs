using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Xml.Linq;

namespace Duet.E2E
{
    sealed class UiNode
    {
        public string Text;
        public int X;
        public int Y;
    }

    sealed class Phone
    {
        public const string Package = "com.projectgraphite.duet";

        readonly string adb;
        readonly string serial;
        readonly string apk;

        public Phone(string adb, string serial, string apk)
        {
            this.adb = adb;
            this.serial = serial;
            this.apk = apk;
        }

        public Task<string> ReinstallAsync() => RunAsync("install -r \"" + apk + "\"");

        public Task<string> RunAsync(string arguments) => Task.Run(() =>
        {
            using (var process = Process.Start(new ProcessStartInfo(adb, "-s " + serial + " " + arguments)
            {
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8
            }))
            {
                var output = process.StandardOutput.ReadToEndAsync();
                var errors = process.StandardError.ReadToEndAsync();
                if (!process.WaitForExit(60000))
                {
                    process.Kill();
                    throw new TimeoutException("adb " + arguments + " did not finish in 60 s");
                }
                return (output.Result + errors.Result).Trim();
            }
        });

        public Task<string> ShellAsync(string command) => RunAsync("shell " + command);

        public Task<string> LaunchAsync() => ShellAsync("monkey -p " + Package + " -c android.intent.category.LAUNCHER 1");

        public async Task<List<UiNode>> ScreenAsync()
        {
            var dump = await RunAsync("exec-out uiautomator dump /dev/tty");
            var start = dump.IndexOf("<?xml", StringComparison.Ordinal);
            var end = dump.LastIndexOf("</hierarchy>", StringComparison.Ordinal);
            if (start < 0 || end < 0) return new List<UiNode>();
            return XDocument.Parse(dump.Substring(start, end + "</hierarchy>".Length - start)).Descendants("node")
                .Select(node => new { Text = !string.IsNullOrEmpty((string)node.Attribute("text")) ? (string)node.Attribute("text") : (string)node.Attribute("content-desc") ?? "", Bounds = Regex.Matches((string)node.Attribute("bounds") ?? "", @"\d+").Cast<Match>().Select(m => int.Parse(m.Value)).ToArray() })
                .Where(node => node.Text.Length > 0 && node.Bounds.Length == 4)
                .Select(node => new UiNode { Text = node.Text, X = (node.Bounds[0] + node.Bounds[2]) / 2, Y = (node.Bounds[1] + node.Bounds[3]) / 2 })
                .ToList();
        }

        public async Task<UiNode> WaitForAsync(string what, Func<UiNode, bool> match, int seconds)
        {
            var deadline = DateTime.UtcNow.AddSeconds(seconds);
            while (true)
            {
                var screen = await ScreenAsync();
                var found = screen.FirstOrDefault(match);
                if (found != null) return found;
                if (DateTime.UtcNow > deadline) throw new TimeoutException("waited " + seconds + " s for the phone to show " + what + "; it shows: " + string.Join(" | ", screen.Select(n => n.Text)));
                await Task.Delay(500);
            }
        }

        public async Task WaitUntilGoneAsync(string what, Func<UiNode, bool> match, int seconds)
        {
            var deadline = DateTime.UtcNow.AddSeconds(seconds);
            while ((await ScreenAsync()).Any(match))
            {
                if (DateTime.UtcNow > deadline) throw new TimeoutException("waited " + seconds + " s for the phone to stop showing " + what);
                await Task.Delay(500);
            }
        }

        public async Task TapScrolledAsync(string text, bool restore = true, int maxY = 2000)
        {
            for (var swipes = 0; ; swipes++)
            {
                var node = (await ScreenAsync()).FirstOrDefault(n => n.Text == text);
                if (node != null && node.Y < maxY)
                {
                    await ShellAsync("input tap " + node.X + " " + node.Y);
                    for (; restore && swipes > 0; swipes--) await ShellAsync("input swipe 540 700 540 1800 300");
                    return;
                }
                if (swipes == 6) throw new TimeoutException("the phone never brought \"" + text + "\" on screen");
                await ShellAsync("input swipe 540 1800 540 700 300");
            }
        }

        public Task SetToggleAsync(string text, bool on) => ToggleAsync(text, on);

        public async Task<bool> ToggleAsync(string text, bool? on = null)
        {
            for (var swipe = 0; swipe < 6; swipe++) await ShellAsync("input swipe 540 700 540 1800 200");
            for (var swipes = 0; swipes < 10; swipes++)
            {
                var dump = await RunAsync("exec-out uiautomator dump /dev/tty");
                var start = dump.IndexOf("<?xml", StringComparison.Ordinal);
                var end = dump.LastIndexOf("</hierarchy>", StringComparison.Ordinal);
                var nodes = start < 0 || end < 0 ? new XElement[0] : XDocument.Parse(dump.Substring(start, end + "</hierarchy>".Length - start)).Descendants("node").ToArray();
                Func<XElement, int[]> bounds = node => Regex.Matches((string)node.Attribute("bounds") ?? "", @"\d+").Cast<Match>().Select(m => int.Parse(m.Value)).ToArray();
                var label = nodes.FirstOrDefault(node => (string)node.Attribute("text") == text);
                var row = label?.Ancestors("node").FirstOrDefault(node => (string)node.Attribute("checkable") == "true");
                if (row != null && bounds(row)[3] < 2100)
                {
                    var box = bounds(row);
                    var isOn = (string)row.Attribute("checked") == "true";
                    if (on == null || isOn == on) return isOn;
                    await ShellAsync("input tap " + (box[0] + box[2]) / 2 + " " + (box[1] + box[3]) / 2);
                    return on.Value;
                }
                await ShellAsync("input swipe 540 1800 540 900 300");
            }
            throw new TimeoutException("the phone never brought the \"" + text + "\" switch on screen");
        }

        public async Task TapAsync(string text)
        {
            var node = await WaitForAsync("\"" + text + "\"", n => n.Text == text, 15);
            await ShellAsync("input tap " + node.X + " " + node.Y);
        }
    }
}
