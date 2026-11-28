using System;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace Duet.E2E
{
    sealed partial class Harness
    {
        async Task PhoneVideo(string what, int width = 1280, int height = 720, Task<Tuple<int, string>> reading = null)
        {
            var result = CameraResult(await (reading ?? ReadCamera(300, width, height, "--expect-video 100")), width + "x" + height + ", " + what);
            Expect(result["pass"] == "1" && result["pattern"] == "0", "phone video in at least 100 frames with no unrecognised frames and increasing timestamps");
        }
        async Task PhoneWindowsCamera()
        {
            var camera = Of<CameraFeature>();
            if (camera.State == CameraState.Unavailable) throw new ScenarioSkipped("the Duet camera is unavailable on this PC: " + camera.Detail);
            await phone.ShellAsync("pm grant " + Phone.Package + " android.permission.CAMERA");
            await phone.ShellAsync("appops set " + Phone.Package + " SYSTEM_ALERT_WINDOW default");
            try
            {
                await phone.LaunchAsync();
                await Until("the PC to be connected", () => link.State == LinkState.Connected, 30);
                await CameraSettled();
                foreach (var size in new[] { Tuple.Create(1280, 720), Tuple.Create(1920, 1080) })
                {
                    await PhoneVideo("app on screen", size.Item1, size.Item2);
                    var closed = DateTime.UtcNow;
                    await Until("the linger to stop the phone's camera", () => camera.State == CameraState.Idle, 10);
                    Console.WriteLine("  phone camera stopped " + (DateTime.UtcNow - closed).TotalSeconds.ToString("0.0") + " s after the client closed the camera; phone service types now " + Regex.Match(await phone.ShellAsync("dumpsys activity services " + Phone.Package), @"types=0x[0-9a-f]+").Value);
                }

                await phone.ShellAsync("appops set " + Phone.Package + " SYSTEM_ALERT_WINDOW allow");
                await phone.ShellAsync("input keyevent KEYCODE_HOME");
                await Task.Delay(2000);
                await PhoneVideo("app in the background with the overlay grant");
                await Until("the linger to stop the phone's camera", () => camera.State == CameraState.Idle, 10);

                await phone.ShellAsync("appops set " + Phone.Package + " SYSTEM_ALERT_WINDOW default");
                await phone.ReinstallAsync();
                await Until("the PC to reconnect after the reinstall started the service without the app", () => link.State == LinkState.Connected, 60);
                await Task.Delay(3000);
                PopupsOn(PopupKind.Errors);
                var mark = toasts.Count;
                var opened = DateTime.UtcNow;
                var reading = ReadCamera(900, 1280, 720, "--expect-video 100");
                await Until("the camera feature to wait for a tap on the phone", () => camera.State == CameraState.WaitingOnPhone && camera.Detail == "tap", 30);
                Expect(toasts.Skip(mark).Count(t => t.Item1.StartsWith("Tap Duet on")) == 1, "one toast asking to tap the phone");
                await TapNotification(n => n.Text == TapTitle, "the camera tap notification");
                Console.WriteLine("  harness tapped the notification " + (DateTime.UtcNow - opened).TotalMilliseconds.ToString("0") + " ms after opening the camera");
                await Until("the camera feature to stream after the tap", () => camera.State == CameraState.Streaming, 20);
                await PhoneVideo("after a tap on the phone", reading: reading);
                await Until("the linger to stop the phone's camera", () => camera.State == CameraState.Idle, 10);
            }
            finally
            {
                await phone.ShellAsync("appops set " + Phone.Package + " SYSTEM_ALERT_WINDOW default");
            }
        }
    }
}
