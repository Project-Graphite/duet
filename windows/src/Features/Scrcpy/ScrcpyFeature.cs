using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;

namespace Duet
{
    partial class Settings
    {
        public int VideoBitrateMbps = 16;
        public int FrameRateLimit;
        public int MaxSize;
        public bool TurnScreenOff = true;
        public int AudioDelayMs = 100;
    }

    sealed class ScrcpyFeature : Feature, IUsbMirror
    {
        const string EngineMissing = "Duet's scrcpy engine is missing. Reinstall Duet.";

        readonly ScrcpyProcess engine;
        readonly WirelessScrcpy wireless;
        int attempt;

        public ScrcpyFeature(PhoneLink link, WirelessScrcpy wireless) : base(link)
        {
            this.wireless = wireless;
            engine = new ScrcpyProcess(link.OnUi);
            link.PcAway += Stop;
        }

        public bool Starting { get; private set; }
        public bool Running => engine.Running;
        public string RecordPath { get; set; }
        public System.Action<string> RecordingFinished { get; set; }
        public System.Action StartFailed { get; set; }

        public bool Available => Link.Phone != null && !Link.OverAway;
        public bool Chosen => Link.Settings.ScreenUsb && Available;

        public override bool Active => Running;
        public override string Status => Link.OverAway ? LinkText.NeedsLocal : Running ? "Showing with scrcpy" : Starting ? "Starting…" : null;

        public override IEnumerable<PageSection> CreateSections()
        {
            yield return new PageSection(null, new ScrcpyView(Link, this), "Phone screen");
        }

        public async void Start()
        {
            if (Starting || Running || !Available) return;
            if (wireless.Busy)
            {
                ReportError("Could not show your phone's screen", "Stop the wireless scrcpy session before starting USB mirroring.");
                return;
            }
            var current = ++attempt;
            var phone = Link.Phone;
            Starting = true;
            ClearResult();
            Notify();
            string title = null;
            string problem = null;
            try
            {
                await engine.Stopped;
                var serials = await Task.Run(() => Adb.PhoneSerials(Adb.UsbDevices(), phone.Model));
                if (current != attempt) return;
                if (serials.Length == 0)
                {
                    title = "Connect " + phone.Name + " with a USB cable";
                    problem = "Turn on USB debugging in Developer options on the phone, connect the cable and allow this PC when the phone asks.";
                }
                else if (serials.Length > 1)
                {
                    title = "More than one " + phone.Model + " is connected";
                    problem = "Unplug the other phones so Duet shows " + phone.Name + ", then try again.";
                }
                else engine.Launch(serials[0], Link.Settings, phone.Name, (failed, reason) =>
                {
                    Notify();
                    if (failed) ReportError("Showing the screen stopped", reason);
                }, RecordPath, RecordingFinished);
            }
            catch (Win32Exception error)
            {
                Log.Write("scrcpy (USB): " + Log.Describe(error));
                title = "Could not show your phone's screen";
                problem = new[] { 2, 3, 267 }.Contains(error.NativeErrorCode) ? EngineMissing : "Windows couldn't start scrcpy (USB): " + error.Message;
            }
            finally
            {
                if (current == attempt)
                {
                    Starting = false;
                    Notify();
                }
            }
            if (problem == null || current != attempt) return;
            StartFailed?.Invoke();
            ReportError(title, problem);
        }
        public void Stop()
        {
            attempt++;
            Starting = false;
            engine.Kill();
            Notify();
        }

        public void ApplySettings()
        {
            if (!Running) return;
            engine.Kill();
            Start();
        }

        public override void Shutdown() => engine.Kill();
    }
}
