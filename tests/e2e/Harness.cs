using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace Duet.E2E
{
    sealed class ScenarioSkipped : Exception
    {
        public ScenarioSkipped(string message) : base(message)
        {
        }
    }

    sealed class ScenarioFailure : Exception
    {
        public ScenarioFailure(string message) : base(message)
        {
        }
    }

    sealed partial class Harness
    {
        readonly Dispatcher dispatcher;
        readonly Phone phone;
        readonly string nativeTools;
        readonly string renders;
        readonly string relayCode;
        readonly List<Tuple<string, string, string>> toasts = new List<Tuple<string, string, string>>();
        readonly List<Toast> richToasts = new List<Toast>();
        public readonly List<Exception> Unhandled = new List<Exception>();
        readonly FakeAwayPortMapper awayMapper = new FakeAwayPortMapper();
        PhoneLink link;
        Features features;
        DiscoveryRelay relay;
        DateTime cameraCreatedAt;
        double startupMs;

        public Harness(Dispatcher dispatcher, Phone phone, string nativeTools, string renders, string relayCode)
        {
            this.dispatcher = dispatcher;
            this.phone = phone;
            this.nativeTools = nativeTools;
            this.renders = renders;
            this.relayCode = relayCode;
        }

        Dictionary<string, Func<Task>> Scenarios() => new Dictionary<string, Func<Task>>
        {
            ["startup"] = Startup,
            ["discovery"] = DiscoveryStarted,
            ["ui-unpaired"] = UiUnpaired,
            ["ui-changelog"] = UiChangelog,
            ["fake-bad-nonce"] = FakeBadNonce,
            ["fake-pair"] = FakePair,
            ["ui-bindings"] = UiBindings,
            ["ui-palette"] = UiPalette,
            ["fake-malformed"] = FakeMalformed,
            ["fake-stream"] = FakeStream,
            ["fake-camera"] = FakeCamera,
            ["fake-screen"] = FakeScreen,
            ["fake-wireless-scrcpy"] = FakeWirelessScrcpy,
            ["fake-apps"] = FakeApps,
            ["fake-pc-screen"] = FakePcScreen,
            ["fake-pc-audio"] = FakePcAudio,
            ["fake-lock-service"] = FakeLockService,
            ["fake-pc-remote"] = FakePcRemote,
            ["fake-stagehand"] = FakeStagehandScenario,
            ["fake-lattice"] = FakeLattice,
            ["fake-audio"] = FakeAudio,
            ["fake-grants"] = FakeGrants,
            ["fake-sync"] = FakeSync,
            ["fake-storage"] = FakeStorage,
            ["fake-clipboard-image"] = FakeClipboardImage,
            ["fake-notifications"] = FakeNotifications,
            ["fake-media"] = FakeMedia,
            ["fake-messages"] = FakeMessages,
            ["fake-calls"] = FakeCalls,
            ["fake-photos"] = FakePhotos,
            ["fake-previews"] = FakePreviews,
            ["fake-safety"] = FakeSafety,
            ["fake-contract"] = FakeContract,
            ["fake-beacon"] = FakeBeacon,
            ["fake-agents"] = FakeAgents,
            ["fake-update"] = FakeUpdate,
            ["fake-popups"] = FakePopups,
            ["fake-cards"] = FakeCards,
            ["fake-features"] = FakeFeatures,
            ["settings-compat"] = SettingsCompat,
            ["fake-reinstalled"] = FakeReinstalled,
            ["fake-away"] = FakeAwayRoute,
            ["fake-handover"] = FakeHandover,
            ["fake-relay"] = FakeRelay,
            ["phone-pair-decline"] = PhonePairDecline,
            ["phone-pair-busy"] = PhonePairBusy,
            ["phone-pair-cancel"] = PhonePairCancel,
            ["phone-pair"] = PhonePair,
            ["phone-ring"] = PhoneRing,
            ["phone-clipboard"] = PhoneClipboard,
            ["phone-files"] = PhoneFiles,
            ["phone-notification"] = PhoneNotification,
            ["phone-camera"] = PhoneCamera,
            ["phone-windows-camera"] = PhoneWindowsCamera,
            ["phone-grants"] = PhoneGrantsScenario,
            ["phone-screen-tier0"] = PhoneScreenTier0,
            ["phone-audio"] = PhoneAudio,

            ["phone-requests"] = PhoneRequests,
            ["phone-setup"] = PhoneSetup,
            ["phone-screen-tier1"] = PhoneScreenTier1,

            ["phone-stop"] = PhoneStop,
            ["phone-disconnect-pc"] = PhoneDisconnectFromPc,
            ["phone-disconnect-phone"] = PhoneDisconnectFromPhone,
            ["phone-reconnect"] = PhoneReconnect,
            ["phone-malformed"] = PhoneMalformed,
            ["phone-forget"] = PhoneForget,
            ["phone-crosscheck"] = PhoneCrossCheck,
            ["phone-beacon"] = PhoneBeacon,
            ["phone-agents"] = PhoneAgents,
            ["phone-lattice"] = PhoneLattice,
            ["phone-stagehand"] = PhoneStagehand,
            ["phone-changelog"] = PhoneChangelog,
            ["phone-crosscheck-2"] = PhoneCrossCheck2,
            ["perf"] = Perf,
            ["ui-gallery"] = UiGallery,
            ["ui-live"] = UiLive,
            ["ui-scale"] = UiScale,
            ["phone-away"] = PhoneAway,
            ["phone-handover"] = PhoneHandover,
            ["phone-relay"] = PhoneRelay,
            ["phone-pc-screen"] = PhonePcScreen,
            ["phone-pc-remote"] = PhonePcRemote,
            ["shutdown"] = Shutdown
        };

        public async Task<int> RunAsync(string[] names)
        {
            var scenarios = Scenarios();
            var unknown = names.Where(n => !scenarios.ContainsKey(n)).ToList();
            if (unknown.Count > 0) throw new ArgumentException("Unknown scenarios: " + string.Join(", ", unknown) + ". Known: " + string.Join(", ", scenarios.Keys));
            if (phone == null && names.Any(n => n.StartsWith("phone-"))) throw new ArgumentException("Phone scenarios need --adb and --serial.");
            if (names.Contains("fake-camera") || names.Contains("phone-windows-camera")) throw new ArgumentException("The camera scenarios stay off until DuetMedia.dll can start the virtual camera on the test pipe: DuetCameraStart only opens the product pipe, which the installed Duet holds.");
            WatchBindings();
            var startup = System.Diagnostics.Stopwatch.StartNew();
            if (phone != null)
            {
                awayMapper.Endpoint = null;
                Adb.ServerPort = "5039";
            }
            link = new PhoneLink(dispatcher, awayMapper, new IPEndPoint(IPAddress.Loopback, 0),
                port => phone == null ? new[] { "[2001:db8::10]:" + port } : new string[0]);
            link.Settings.CameraEnabled = names.Contains("fake-camera") || names.Contains("phone-windows-camera");
            features = new Features(link, LockServiceHost(), pcAudioHost, mediaKeys, linkOpener, nowPlaying, stagehand.Port);
            startupMs = startup.Elapsed.TotalMilliseconds;
            cameraCreatedAt = DateTime.UtcNow;
            link.Settings.ConnectOver = ConnectOver.WiFi;
            link.Settings.ClipboardMode = "off";
            link.Settings.CheckForUpdates = false;
            link.Settings.Save();
            link.Toast += Record;
            foreach (var feature in features.All)
            {
                feature.Toast += Record;
                feature.RichToast += toast =>
                {
                    if (!Popups.Allows(link.Settings, toast.Kind)) return;
                    richToasts.Add(toast);
                    Record(toast.Kind, toast.Title, toast.Text, null);
                };
            }
            var failed = new List<string>();
            var skipped = 0;
            using (relay = new DiscoveryRelay(link.PcId, phone != null))
            {
                link.Start();
                foreach (var name in names)
                {
                    var started = DateTime.UtcNow;
                    var unhandled = Unhandled.Count;
                    Console.WriteLine("RUN  " + name);
                    try
                    {
                        if (phone != null && link.Phone != null && name.StartsWith("phone-")) await PhoneBaseline();
                        Popups.SetAll(link.Settings, false);
                        await scenarios[name]();
                        Expect(Unhandled.Count == unhandled, "no exception reached the UI thread");
                        Console.WriteLine("PASS " + name + " (" + (DateTime.UtcNow - started).TotalSeconds.ToString("0.0") + " s)");
                    }
                    catch (ScenarioSkipped skip)
                    {
                        Console.WriteLine("SKIP " + name + ": " + skip.Message);
                        skipped++;
                    }
                    catch (Exception error)
                    {
                        Console.WriteLine("FAIL " + name + ": " + (error is ScenarioFailure || error is TimeoutException ? error.Message : error.ToString()));
                        failed.Add(name);
                    }
                }
            }
            Console.WriteLine((names.Length - failed.Count - skipped) + " passed, " + skipped + " skipped, " + failed.Count + " failed" + (failed.Count > 0 ? ": " + string.Join(", ", failed) : ""));
            return failed.Count > 0 ? 1 : 0;
        }

        T Of<T>() where T : Feature => features.All.OfType<T>().Single();

        void PopupsOn(params PopupKind[] kinds)
        {
            foreach (var kind in kinds) Popups.Set(link.Settings, kind, true);
        }

        void Record(PopupKind kind, string title, string text, string path)
        {
            if (!Popups.Allows(link.Settings, kind)) return;
            toasts.Add(Tuple.Create(title, text, path));
            Console.WriteLine("  toast: " + title + " | " + text);
        }

        static void Expect(bool condition, string what)
        {
            if (!condition) throw new ScenarioFailure("expected " + what);
        }

        static async Task Until(string what, Func<bool> condition, int seconds)
        {
            var deadline = DateTime.UtcNow.AddSeconds(seconds);
            while (!condition())
            {
                if (DateTime.UtcNow > deadline) throw new TimeoutException("waited " + seconds + " s for " + what);
                await Task.Delay(200);
            }
        }

        async Task<Tuple<string, string, string>> Toasted(string titleStart, int after, int seconds)
        {
            await Until("a toast starting \"" + titleStart + "\"", () => toasts.Skip(after).Any(t => t.Item1.StartsWith(titleStart)), seconds);
            return toasts.Skip(after).First(t => t.Item1.StartsWith(titleStart));
        }
    }
}
