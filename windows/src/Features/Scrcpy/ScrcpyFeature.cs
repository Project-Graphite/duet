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

    sealed class ScrcpyFeature : Feature
    {
        const string EngineMissing = "Duet's USB mirroring engine is missing. Reinstall Duet.";

        readonly ScrcpyProcess engine;
        int attempt;

        public ScrcpyFeature(PhoneLink link) : base(link)
        {
            engine = new ScrcpyProcess(link.OnUi);
            link.PcAway += Stop;
        }

        public bool Starting { get; private set; }
        public bool Running => engine.Running;

        public override string Title => "Phone screen over USB";
        public override string Glyph => "Monitor";
        public override bool Active => Running;
        public override string Status => Link.OverAway ? LinkText.NeedsLocal : Running ? "Mirroring" : Starting ? "Starting…" : null;

        public override IEnumerable<FeatureAction> TrayItems()
        {
            if (Link.OverAway && !Running && !Starting) yield break;
            yield return Running || Starting ? new FeatureAction("Stop phone screen over USB", Stop) : new FeatureAction("Show phone screen over USB", Start);
        }

        public FeatureAction PageAction => Running ? new FeatureAction("Stop phone screen", Stop)
            : Starting ? new FeatureAction("Cancel", Stop)
            : Link.Phone == null || Link.OverAway ? null
            : new FeatureAction("Show phone screen", Start);

        public override IEnumerable<FeatureAction> HeaderActions() => Enumerable.Empty<FeatureAction>();

        public async void Start()
        {
            if (Starting || Running || Link.Phone == null || Link.OverAway) return;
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
                    problem = "Unplug the other phones so Duet mirrors " + phone.Name + ", then try again.";
                }
                else engine.Launch(serials[0], Link.Settings, phone.Name, (failedEarly, reason) =>
                {
                    Notify();
                    if (failedEarly) ReportError("USB mirroring stopped", reason);
                });
            }
            catch (Win32Exception error)
            {
                Log.Write("usb mirroring: " + Log.Describe(error));
                title = "Could not mirror over USB";
                problem = new[] { 2, 3, 267 }.Contains(error.NativeErrorCode) ? EngineMissing : "Windows couldn't start USB mirroring: " + error.Message;
            }
            finally
            {
                if (current == attempt)
                {
                    Starting = false;
                    Notify();
                }
            }
            if (problem != null && current == attempt) ReportError(title, problem);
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
