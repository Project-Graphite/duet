using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace Duet.E2E
{
    sealed partial class Harness
    {
        Task<Tuple<int, string>> RunTool(string tool, string arguments, int seconds) => Task.Run(() =>
        {
            using (var process = Process.Start(new ProcessStartInfo(Path.Combine(nativeTools, tool), arguments)
            {
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            }))
            {
                var output = process.StandardOutput.ReadToEndAsync();
                var errors = process.StandardError.ReadToEndAsync();
                if (!process.WaitForExit(seconds * 1000))
                {
                    process.Kill();
                    throw new TimeoutException(tool + " did not finish in " + seconds + " s");
                }
                return Tuple.Create(process.ExitCode, (output.Result + errors.Result).Trim().Replace("\r", "").Replace("\n", " | "));
            }
        });

        Task<Tuple<int, string>> ReadCamera(int frames, int width = 1280, int height = 720, string expect = "") =>
            RunTool("DuetCameraClient.exe", "read --name \"Duet (Windows Virtual Camera)\" --width " + width + " --height " + height + " --frames " + frames + " " + expect, 90);

        Dictionary<string, string> CameraResult(Tuple<int, string> read, string what)
        {
            var line = Regex.Match(read.Item2, @"RESULT [^|]*");
            Expect(line.Success, "a RESULT line from the camera client for " + what + ", got " + read.Item2);
            Console.WriteLine("  Windows camera, " + what + ": " + line.Value.Trim());
            return line.Value.Substring(7).Trim().Split(' ').Select(pair => pair.Split('=')).ToDictionary(pair => pair[0], pair => pair[1]);
        }

        Task CameraSettled() => Task.Delay(Math.Max(0, 6000 - (int)(DateTime.UtcNow - cameraCreatedAt).TotalMilliseconds));

        static Task ServeFile(FakeSession phoneSide, byte[] file, byte[] ready) => Task.Run(async () =>
        {
            var clock = Stopwatch.StartNew();
            var frames = 0;
            try
            {
                if (ready != null) phoneSide.WriteBytes(ready);
                for (var offset = 0; offset < file.Length && phoneSide.EndReason == null;)
                {
                    var packet = new byte[13 + (int)(((uint)file[offset + 9] << 24) | ((uint)file[offset + 10] << 16) | ((uint)file[offset + 11] << 8) | file[offset + 12])];
                    Buffer.BlockCopy(file, offset, packet, 0, packet.Length);
                    offset += packet.Length;
                    phoneSide.WriteBytes(packet);
                    if ((packet[0] & 1) == 1) continue;
                    var due = ++frames * 1000 / 30 - clock.ElapsedMilliseconds;
                    if (due > 0) await Task.Delay((int)due);
                }
            }
            catch (Exception error) when (error is IOException || error is ObjectDisposedException)
            {
                return;
            }
        });

        async Task<byte[]> EncodedPattern(int width, int height, int seconds)
        {
            var file = Path.Combine(Log.DataDir, "pattern-" + width + "x" + height + "-" + seconds + "s.bin");
            var encoded = await RunTool("DuetFeed.exe", "encode --width " + width + " --height " + height + " --fps 30 --seconds " + seconds + " --out \"" + file + "\"", 180);
            Expect(encoded.Item1 == 0 && File.Exists(file), "DuetFeed to encode the " + width + "x" + height + " pattern, got " + encoded.Item2);
            return File.ReadAllBytes(file);
        }

        async Task DecodedPatternFrames(int width, int height)
        {
            var pattern = await EncodedPattern(width, height, 20);
            var reading = ReadCamera(300, width, height, "--expect-stream 150");
            var phoneSide = await AcceptFakeStream(width, height);
            var serving = ServeFile(phoneSide, pattern, ReadyLineFor(width, height));
            var read = await reading;
            Expect(CameraResult(read, width + "x" + height + " test pattern")["pass"] == "1" && read.Item1 == 0, "at least 150 decoded pattern frames at " + width + "x" + height + " with no unrecognised frames and increasing timestamps");
            await Until("the linger to close the phone stream", () => phoneSide.EndReason != null, 10);
            await serving;
            phoneSide.Dispose();
        }
        async Task<FakeSession> AcceptCameraStream()
        {
            var phoneSide = await AcceptFakeStream();
            phoneSide.WriteBytes(ReadyLine);
            await Until("the camera feature to stream", () => Of<CameraFeature>().State == CameraState.Streaming, 5);
            return phoneSide;
        }

        async Task FakeCamera()
        {
            var camera = Of<CameraFeature>();
            if (camera.State == CameraState.Unavailable) throw new ScenarioSkipped("the Duet camera is unavailable on this PC: " + camera.Detail);
            Expect(camera.State == CameraState.Idle, "an idle virtual camera, got " + camera.State + " " + camera.Detail);
            await CameraSettled();
            await DecodedPatternFrames(1280, 720);
            await DecodedPatternFrames(1920, 1080);

            var reading = ReadCamera(120);
            var phoneSide = await AcceptCameraStream();
            var read = await reading;
            Console.WriteLine("  first open: " + read.Item2.Replace("\r", "").Replace("\n", " | "));
            Expect(read.Item1 == 0 && CameraResult(read, "placeholder only")["placeholder"] == "120", "the camera client to read the placeholder while the fake phone sends no frames");
            var closedAt = DateTime.UtcNow;
            await Task.Delay(2000);
            Expect(phoneSide.EndReason == null && camera.State == CameraState.Streaming, "the phone stream to linger after the app closed the camera");
            var again = await ReadCamera(30);
            Expect(again.Item1 == 0 && phoneSide.EndReason == null, "a reopen within the linger to reuse the phone stream");
            closedAt = DateTime.UtcNow;
            await Until("the linger to close the phone stream", () => phoneSide.EndReason != null, 10);
            var linger = (DateTime.UtcNow - closedAt).TotalSeconds;
            Console.WriteLine("  phone stream closed " + linger.ToString("0.0") + " s after the app closed the camera");
            Expect(linger >= 4.5 && linger <= 6.5 && camera.State == CameraState.Idle, "a linger of about 5 s, then idle");
            phoneSide.Dispose();

            reading = ReadCamera(900);
            phoneSide = await AcceptCameraStream();
            link.Settings.CameraFacing = CameraFacing.Front;
            camera.ApplyFacing();
            Expect((await phoneSide.ReadAsync(5)).Str("value") == "front", "a live facing switch to reach the phone");
            link.Settings.CameraFacing = CameraFacing.Back;
            var retries = new double[2];
            for (var attempt = 0; attempt < retries.Length; attempt++)
            {
                phoneSide.Dispose();
                await Until("the camera feature to notice the lost stream", () => camera.State == CameraState.Interrupted, 5);
                var lostAt = DateTime.UtcNow;
                phoneSide = await AcceptFakeStream();
                retries[attempt] = (DateTime.UtcNow - lostAt).TotalSeconds;
                phoneSide.WriteBytes(ReadyLine);
                await Until("the camera feature to stream again", () => camera.State == CameraState.Streaming, 5);
            }
            Console.WriteLine("  retries after a lost stream: " + string.Join(", ", retries.Select(r => r.ToString("0.0") + " s")));
            Expect(retries[0] >= 1.5 && retries[0] <= 3 && retries[1] >= 3.5 && retries[1] <= 5.5, "retries after about 2 s, then 4 s");
            phoneSide.Dispose();

            PopupsOn(PopupKind.Errors);
            var pendingAt = toasts.Count;
            await Until("the camera feature to retry", () => camera.State == CameraState.Starting, 10);
            phoneSide = await AcceptFakeStream();
            phoneSide.Write(Json.Message("streamPending", "reason", "tap"));
            phoneSide.Write(Json.Message("streamPending", "reason", "tap"));
            await Until("the pending reason to show", () => camera.State == CameraState.WaitingOnPhone && camera.Detail == "tap", 5);
            await Task.Delay(500);
            Expect(toasts.Skip(pendingAt).Count(t => t.Item1.StartsWith("Tap Duet on")) == 1, "exactly one tap toast for repeated pending lines");
            phoneSide.WriteBytes(ReadyLine);
            await Until("the camera feature to stream after the tap", () => camera.State == CameraState.Streaming, 5);
            Expect((await reading).Item1 == 0, "the camera client to keep reading through the retries");
            phoneSide.Dispose();

            link.Settings.CameraEnabled = false;
            camera.ApplyEnabled();
            Expect(camera.State == CameraState.Off, "the camera off after the setting is turned off");
            Expect(!(await RunTool("DuetCameraClient.exe", "list", 30)).Item2.Contains("Duet (Windows Virtual Camera)"), "the virtual camera to be removed when the setting is off");
        }
    }
}
