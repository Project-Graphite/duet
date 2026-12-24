using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace Duet.E2E
{
    sealed class BitReader
    {
        readonly byte[] data;
        int position;

        public BitReader(byte[] data)
        {
            this.data = data;
        }

        public int Bit() => (data[position >> 3] >> (7 - (position++ & 7))) & 1;

        public int Bits(int count)
        {
            var value = 0;
            while (count-- > 0) value = (value << 1) | Bit();
            return value;
        }

        public int Ue()
        {
            var zeros = 0;
            while (Bit() == 0) zeros++;
            return (1 << zeros) - 1 + Bits(zeros);
        }

        public int Se()
        {
            var code = Ue();
            return (code & 1) == 1 ? (code + 1) / 2 : -(code / 2);
        }
    }

    sealed partial class Harness
    {
        const string TapTitle = "Your PC wants to use the camera";

        static List<int> NalTypes(byte[] data)
        {
            var types = new List<int>();
            for (var i = 0; i + 3 < data.Length; i++)
                if (data[i] == 0 && data[i + 1] == 0 && data[i + 2] == 1) types.Add(data[i + 3] & 0x1F);
            return types;
        }

        static string SpsSize(byte[] config)
        {
            var start = Enumerable.Range(0, config.Length - 3).First(i => config[i] == 0 && config[i + 1] == 0 && config[i + 2] == 1 && (config[i + 3] & 0x1F) == 7) + 4;
            var rbsp = new List<byte>();
            for (var i = start; i < config.Length && !(i + 2 < config.Length && config[i] == 0 && config[i + 1] == 0 && config[i + 2] == 1); i++)
                if (!(config[i] == 3 && rbsp.Count >= 2 && rbsp[rbsp.Count - 1] == 0 && rbsp[rbsp.Count - 2] == 0)) rbsp.Add(config[i]);
            var reader = new BitReader(rbsp.ToArray());
            var profile = reader.Bits(8);
            reader.Bits(8);
            var level = reader.Bits(8);
            reader.Ue();
            var chroma = 1;
            if (new[] { 100, 110, 122, 244, 44, 83, 86, 118, 128, 138, 139, 134, 135 }.Contains(profile))
            {
                chroma = reader.Ue();
                if (chroma == 3) reader.Bit();
                reader.Ue();
                reader.Ue();
                reader.Bit();
                if (reader.Bit() == 1) throw new ScenarioFailure("the SPS carries scaling matrices, which this check does not parse");
            }
            reader.Ue();
            var pocType = reader.Ue();
            if (pocType == 0) reader.Ue();
            else if (pocType == 1)
            {
                reader.Bit();
                reader.Se();
                reader.Se();
                for (var cycle = reader.Ue(); cycle > 0; cycle--) reader.Se();
            }
            reader.Ue();
            reader.Bit();
            var widthInMbs = reader.Ue() + 1;
            var heightInUnits = reader.Ue() + 1;
            var frameMbsOnly = reader.Bit();
            if (frameMbsOnly == 0) reader.Bit();
            reader.Bit();
            var crop = reader.Bit() == 1 ? new[] { reader.Ue(), reader.Ue(), reader.Ue(), reader.Ue() } : new int[4];
            var cropX = chroma == 1 || chroma == 2 ? 2 : 1;
            var cropY = (chroma == 1 ? 2 : 1) * (2 - frameMbsOnly);
            return (widthInMbs * 16 - cropX * (crop[0] + crop[1])) + "x" + ((2 - frameMbsOnly) * heightInUnits * 16 - cropY * (crop[2] + crop[3])) + " (profile " + profile + ", level " + level + ")";
        }

        static RecordedPacket[] Frames(IEnumerable<RecordedPacket> packets) => packets.Where(p => !p.Flags.HasFlag(PacketFlags.Config)).ToArray();

        static double Mbps(RecordedPacket[] frames) =>
            frames.Length < 2 ? 0 : frames.Sum(f => (double)f.Payload.Length) * 8 / ((frames.Last().Pts - frames.First().Pts) / 1e6) / 1e6;

        static double Fps(RecordedPacket[] frames) => frames.Length < 2 ? 0 : (frames.Length - 1) / ((frames.Last().Pts - frames.First().Pts) / 1e6);

        static bool IsSwitchConfig(RecordedPacket packet) => packet.Flags.HasFlag(PacketFlags.Config) && packet.Pts == 0;

        static bool IsIdr(RecordedPacket packet) => packet.Flags.HasFlag(PacketFlags.KeyFrame) && NalTypes(packet.Payload).Contains(5);

        static RecordedPacket[] Recent(StreamRecorder recorder, double milliseconds) => Frames(recorder.Packets).Where(f => f.ReceivedMs > recorder.NowMs - milliseconds).ToArray();

        async Task<StreamChannel> StartCamera(StreamRecorder recorder, int seconds, Func<Task> whilePending, int width = 1280, int height = 720)
        {
            var started = recorder.NowMs;
            var channel = link.OpenStream("camera", CameraParameters(width, height), recorder);
            await Until("the camera stream to be ready", () => recorder.ReadyParameters != null || recorder.EndReason != null || (whilePending != null && recorder.PendingReasons.Contains("tap")), seconds);
            if (recorder.ReadyParameters == null && recorder.EndReason == null)
            {
                await whilePending();
                await Until("the camera stream to be ready after the tap", () => recorder.ReadyParameters != null || recorder.EndReason != null, seconds);
            }
            Expect(recorder.EndReason == null, "the camera stream to start, it ended: " + recorder.EndReason);
            var readyMs = recorder.NowMs - started;
            await Until("the first key frame", () => Frames(recorder.Packets).Length > 0, 10);
            var first = recorder.Packets;
            var configTypes = NalTypes(first[0].Payload);
            Expect(first[0].Flags.HasFlag(PacketFlags.Config) && configTypes.Contains(7) && configTypes.Contains(8), "a first config packet with SPS and PPS, got " + first[0].Flags + " with NAL types " + string.Join(",", configTypes));
            Expect(IsIdr(Frames(first)[0]), "the first frame to be a flagged IDR, got " + Frames(first)[0].Flags + " with NAL types " + string.Join(",", NalTypes(Frames(first)[0].Payload)));
            Expect(recorder.ReadyParameters.Int("width") == width && recorder.ReadyParameters.Int("height") == height, "streamReady to carry the requested " + width + "x" + height + ", got " + Json.Write(recorder.ReadyParameters));
            var size = SpsSize(first[0].Payload);
            Console.WriteLine("  camera " + width + "x" + height + ": ready after " + readyMs.ToString("0") + " ms, first key frame after " + (Frames(first)[0].ReceivedMs - started).ToString("0") + " ms, pending [" + string.Join(", ", recorder.PendingReasons) + "], " + Json.Write(recorder.ReadyParameters) + ", SPS " + size);
            Expect(size.StartsWith(width + "x" + height + " "), "the SPS to encode exactly " + width + "x" + height);
            return channel;
        }

        async Task TapNotification(Func<UiNode, bool> match, string what)
        {
            await phone.ShellAsync("cmd statusbar expand-notifications");
            try
            {
                await Task.Delay(1500);
                var node = await phone.WaitForAsync(what, match, 15);
                await phone.ShellAsync("input tap " + node.X + " " + node.Y);
            }
            finally
            {
                await phone.ShellAsync("cmd statusbar collapse");
            }
        }

        async Task PhoneCamera()
        {
            await phone.ShellAsync("pm grant " + Phone.Package + " android.permission.CAMERA");
            await phone.ShellAsync("appops set " + Phone.Package + " SYSTEM_ALERT_WINDOW default");
            try
            {
                await phone.LaunchAsync();
                await Task.Delay(2000);
                await CameraOnScreen();
                await CameraFullHd();
                await CameraScreenOff();
                await CameraStoppedOnPhone();
                await CameraWithStayAvailableOff();
                var badToken = await RawFirstLine(Json.Write(Json.Message("camera", "pcId", link.PcId, "token", Convert.ToBase64String(new byte[32]), "facing", "back", "width", 1280, "height", 720, "fps", 30, "bitrate", 4000000)), link.Phone);
                Expect(badToken == "(closed)", "a camera stream with a bad token to be closed without an answer, got " + badToken);
                await CameraInBackground("after the app was on screen", false, true);
                await CameraInBackground("after a service start without the app, no overlay grant", true, true);
                await phone.ShellAsync("appops set " + Phone.Package + " SYSTEM_ALERT_WINDOW allow");
                await CameraInBackground("after a service start without the app, overlay granted", true, false);
            }
            finally
            {
                await phone.ShellAsync("appops set " + Phone.Package + " SYSTEM_ALERT_WINDOW default");
                await phone.ShellAsync("input keyevent KEYCODE_WAKEUP");
                await phone.ShellAsync("wm dismiss-keyguard");
            }
        }

        async Task<string> HeldWifiLocks()
        {
            var dump = await phone.ShellAsync("dumpsys wifi");
            var start = dump.IndexOf("Locks held:", dump.IndexOf("Locks released:", StringComparison.Ordinal), StringComparison.Ordinal) + "Locks held:".Length;
            return Regex.Replace(dump.Substring(start, dump.IndexOf("mMulticastEnabled", start, StringComparison.Ordinal) - start), @"\s+", " ").Trim();
        }

        async Task CameraOnScreen()
        {
            var recorder = new StreamRecorder(dispatcher, File.Create(Path.Combine(Path.GetDirectoryName(Log.DataDir), "camera-1280x720.h264")));
            var channel = await StartCamera(recorder, 20, null);
            var fps = recorder.ReadyParameters.Int("fps");
            var locksDuring = await HeldWifiLocks();
            await Task.Delay(5000);
            var frames = Frames(recorder.Packets);
            Expect(frames.Zip(frames.Skip(1), (a, b) => b.Pts > a.Pts).All(increasing => increasing), "strictly increasing pts on frames");
            Expect(frames.All(f => f.Flags.HasFlag(PacketFlags.KeyFrame) == NalTypes(f.Payload).Contains(5)), "the key frame flag on exactly the frames that hold an IDR");
            var recent = Recent(recorder, 4000);
            var before = Mbps(recent);
            Console.WriteLine("  camera rate: " + Fps(recent).ToString("0.0") + " fps by pts (ready says " + fps + ", requested 30), " + before.ToString("0.00") + " Mbps (requested 4.00), " + recorder.Packets.Count(p => p.Flags.HasFlag(PacketFlags.Config)) + " config packets");
            Expect(Fps(recent) >= 0.6 * fps.Value && Fps(recent) <= 1.2 * fps.Value, "a frame rate within 60 to 120 % of " + fps);

            var latencies = new List<double>();
            for (var attempt = 0; attempt < 5; attempt++)
            {
                var count = recorder.Packets.Length;
                var asked = recorder.NowMs;
                channel.Send(Json.Message("keyframe"));
                await Until("a key frame after the request", () => recorder.Packets.Skip(count).Any(IsIdr), 3);
                latencies.Add(recorder.Packets.Skip(count).First(IsIdr).ReceivedMs - asked);
                await Task.Delay(700);
            }
            Console.WriteLine("  camera key frame after request: " + string.Join(", ", latencies.Select(l => l.ToString("0"))) + " ms");
            Expect(latencies.Max() < 1000, "every key frame within 1 s of the request");

            var second = new StreamRecorder(dispatcher);
            link.OpenStream("camera", CameraParameters(), second);
            await Until("a second camera stream to end", () => second.EndReason != null, 10);
            Expect(second.EndReason == "busy" && second.ReadyParameters == null, "a second camera stream to be refused as busy, got " + second.EndReason);

            channel.Send(Json.Message("bitrate", "value", 1000000));
            await Task.Delay(1500);
            var mark = recorder.Packets.Length;
            await Task.Delay(4000);
            var after = Mbps(Frames(recorder.Packets.Skip(mark)));
            Console.WriteLine("  camera bitrate: " + before.ToString("0.00") + " Mbps at 4 Mbps requested, " + after.ToString("0.00") + " Mbps after asking for 1 Mbps" + (before < 2 ? "; inconclusive, the picture encodes far below the target" : ""));
            Expect(after > 0 && (before < 2 || after < 1.5), "the bitrate to drop to about 1 Mbps");

            var facings = ((object[])recorder.ReadyParameters["facings"]).Select(Convert.ToString).ToArray();
            Expect(recorder.ReadyParameters.Str("facing") == "back" && facings.Contains("back"), "streamReady to report the back camera in use and among the phone's cameras, got " + Json.Write(recorder.ReadyParameters));
            await ExpectFacingIgnored(recorder, channel, "back", "the camera already in use");
            if (!facings.Contains("front")) await ExpectFacingIgnored(recorder, channel, "front", "a front camera the phone lacks");
            for (var round = 0; round < 2 && facings.Contains("front"); round++)
            {
                var count = recorder.Packets.Length;
                var asked = recorder.NowMs;
                var facing = round == 0 ? "front" : "back";
                channel.Send(Json.Message("facing", "value", facing));
                await Until("a config packet with pts 0 and a key frame after switching to the " + facing + " camera", () =>
                {
                    var since = recorder.Packets.Skip(count).ToArray();
                    var config = Array.FindIndex(since, IsSwitchConfig);
                    return config >= 0 && since.Skip(config + 1).Any(IsIdr);
                }, 5);
                var switched = recorder.Packets.Skip(count).ToArray();
                var newConfig = Array.FindIndex(switched, IsSwitchConfig);
                Console.WriteLine("  camera switch to " + facing + ": config after " + (switched[newConfig].ReceivedMs - asked).ToString("0") + " ms, key frame after " + (switched.Skip(newConfig + 1).First(IsIdr).ReceivedMs - asked).ToString("0") + " ms, " + newConfig + " packets of the old camera after the request, SPS " + SpsSize(switched[newConfig].Payload));
                await Task.Delay(1500);
                File.WriteAllBytes(Path.Combine(Path.GetDirectoryName(Log.DataDir), "camera-" + (round + 1) + "-" + facing + ".h264"), recorder.Packets.Skip(count).SkipWhile(p => !IsSwitchConfig(p)).SelectMany(p => p.Payload).ToArray());
            }
            var all = Frames(recorder.Packets);
            Console.WriteLine("  camera pts " + (all.Zip(all.Skip(1), (a, b) => b.Pts > a.Pts).All(increasing => increasing) ? "stayed" : "did not stay") + " strictly increasing across both switches");

            channel.Close("stopped-on-pc");
            await Until("the PC's stop to end the stream", () => recorder.EndReason != null, 5);
            Expect(recorder.EndReason == "stopped-on-pc" && !recorder.CalledOnUi, "a clean local stop off the UI thread, got " + recorder.EndReason);
            await Task.Delay(1000);
            var locksAfter = await HeldWifiLocks();
            Console.WriteLine("  Wi-Fi locks during the stream: [" + locksDuring + "], after it: [" + locksAfter + "]");
            Expect(Regex.Matches(locksDuring, "WifiLock\\{").Count == 1 && locksDuring.Contains("duet:stream-low-latency") && locksAfter.Length == 0, "exactly the low-latency Wi-Fi lock held during the camera stream and released after it");
        }

        async Task ExpectFacingIgnored(StreamRecorder recorder, StreamChannel channel, string facing, string what)
        {
            var count = recorder.Packets.Length;
            channel.Send(Json.Message("facing", "value", facing));
            await Task.Delay(1500);
            var since = recorder.Packets.Skip(count).ToArray();
            Console.WriteLine("  camera facing " + facing + " for " + what + ": " + (since.Any(IsSwitchConfig) ? "switched" : "ignored") + ", " + Frames(since).Length + " frames in 1.5 s, " + (recorder.EndReason ?? "still open"));
            Expect(!since.Any(IsSwitchConfig) && recorder.EndReason == null && Frames(since).Length > 10, "a facing control for " + what + " to be ignored while the stream continues");
        }

        async Task CameraWithStayAvailableOff()
        {
            await PhoneHome();
            await phone.TapAsync("Settings");
            await phone.TapScrolledAsync("More options", restore: false);
            await phone.SetToggleAsync("Stay available", false);
            try
            {
                var recorder = new StreamRecorder(dispatcher);
                var channel = await StartCamera(recorder, 20, null);
                await phone.ShellAsync("input keyevent KEYCODE_HOME");
                await Task.Delay(15000);
                var frames = Recent(recorder, 2000).Length;
                Expect(recorder.EndReason == null && frames > 0 && link.State == LinkState.Connected, "the camera to keep running 15 s after the app went to the background, got " + (recorder.EndReason ?? "an open stream") + " with " + frames + " frames in the last 2 s, PC link " + link.State);
                channel.Close("stopped-on-pc");
                await Until("the PC's stop to end the stream", () => recorder.EndReason != null, 5);
                var ended = recorder.NowMs;
                await Until("the phone to disconnect once the camera ended", () => link.State != LinkState.Connected, 30);
                var disconnected = recorder.NowMs - ended;
                await Task.Delay(2000);
                var crash = (await phone.ShellAsync("logcat -d -b crash")).Split('\n').FirstOrDefault(l => l.Contains("Exception"));
                Expect(crash == null, "the app not to crash when its service stops, got " + crash?.Trim());
                Console.WriteLine("  camera with Stay available off, app sent to the background: " + frames + " frames in the last 2 of 15 s, stream ended " + recorder.EndReason + ", phone disconnected " + disconnected.ToString("0") + " ms later, PC link then " + link.State);
                Expect(recorder.EndReason == "stopped-on-pc", "the stream to end only when the PC stops it");
            }
            finally
            {
                await PhoneHome();
                await phone.TapAsync("Settings");
                if (!(await phone.ScreenAsync()).Any(node => node.Text == "Stay available")) await phone.TapScrolledAsync("More options", restore: false);
                await phone.SetToggleAsync("Stay available", true);
                await Until("the PC to reconnect after the app reopened", () => link.State == LinkState.Connected, 40);
            }
        }

        async Task CameraFullHd()
        {
            var recorder = new StreamRecorder(dispatcher, File.Create(Path.Combine(Path.GetDirectoryName(Log.DataDir), "camera-1920x1080.h264")));
            var channel = await StartCamera(recorder, 20, null, 1920, 1080);
            await Task.Delay(4000);
            var recent = Recent(recorder, 3000);
            Console.WriteLine("  camera 1920x1080 rate: " + Fps(recent).ToString("0.0") + " fps by pts, " + Mbps(recent).ToString("0.00") + " Mbps (requested 8.00)");
            channel.Close("stopped-on-pc");
            await Until("the 1080p stream to end", () => recorder.EndReason != null, 5);
        }

        async Task CameraScreenOff()
        {
            var recorder = new StreamRecorder(dispatcher);
            var channel = await StartCamera(recorder, 20, null);
            await Task.Delay(2000);
            var on = Fps(Recent(recorder, 2000));
            await phone.ShellAsync("input keyevent KEYCODE_SLEEP");
            await Task.Delay(1000);
            var screen = await phone.ShellAsync("dumpsys power | grep -E 'mWakefulness=|mHoldingDisplaySuspendBlocker'");
            await Task.Delay(5000);
            var off = Recent(recorder, 5000);
            var endedWhileOff = recorder.EndReason;
            await phone.ShellAsync("input keyevent KEYCODE_WAKEUP");
            await phone.ShellAsync("wm dismiss-keyguard");
            await Task.Delay(3000);
            Console.WriteLine("  camera with the screen off (" + Regex.Replace(screen, @"\s+", " ").Trim() + "): " + on.ToString("0.0") + " fps before, " + Fps(off).ToString("0.0") + " fps over 5 s off (" + off.Length + " frames), " + (endedWhileOff == null ? "still open" : "ended: " + endedWhileOff) + ", " + Fps(Recent(recorder, 2500)).ToString("0.0") + " fps after waking" + (recorder.EndReason == null ? "" : ", ended: " + recorder.EndReason));
            channel.Close("stopped-on-pc");
            await Until("the stream to end", () => recorder.EndReason != null, 5);
            await phone.LaunchAsync();
            await Task.Delay(1500);
        }

        async Task CameraStoppedOnPhone()
        {
            var recorder = new StreamRecorder(dispatcher);
            await StartCamera(recorder, 20, null);
            await PhoneHome();
            await phone.TapScrolledAsync("Stop");
            await Until("the phone's stop to end the stream", () => recorder.EndReason != null, 10);
            Expect(recorder.EndReason == "stopped-on-phone", "the end packet reason stopped-on-phone, got " + recorder.EndReason);
        }

        async Task CameraInBackground(string what, bool freshService, bool tapAllowed)
        {
            if (freshService)
            {
                await phone.ReinstallAsync();
                await Until("the PC to reconnect after the reinstall started the service without the app", () => link.State == LinkState.Connected, 60);
            }
            else await phone.ShellAsync("input keyevent KEYCODE_HOME");
            await Task.Delay(3000);
            var marker = "marker-" + Guid.NewGuid().ToString("N");
            await phone.ShellAsync("log -t DuetE2E " + marker);
            var recorder = new StreamRecorder(dispatcher);
            var channel = await StartCamera(recorder, 30, tapAllowed ? () => TapNotification(n => n.Text == TapTitle, "the camera tap notification") : (Func<Task>)null);
            var log = (await phone.ShellAsync("logcat -d -v brief")).Split('\n').SkipWhile(l => !l.Contains(marker))
                .Where(l => Regex.IsMatch(l, @"projectgraphite|duet", RegexOptions.IgnoreCase) && Regex.IsMatch(l, @"camera|foreground|background|activity|overlay|pending|start", RegexOptions.IgnoreCase) && !Regex.IsMatch(l, @"WindowManager|Transition|CoreBackPreview"))
                .Select(l => l.Trim()).Distinct().Take(12).ToList();
            Console.WriteLine("  camera in the background " + what + ": pending [" + string.Join(", ", recorder.PendingReasons) + "]" + string.Concat(log.Select(l => "\n    " + l)));
            channel.Close("stopped-on-pc");
            await Until("the background stream to end", () => recorder.EndReason != null, 5);
            Expect(recorder.CalledOnUi == false, "no stream callback on the UI thread");
        }
    }
}
