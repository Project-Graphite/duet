using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Duet.E2E
{
    sealed partial class Harness
    {
        readonly RecordingMediaKeys mediaKeys = new RecordingMediaKeys();
        readonly RecordingLinkOpener linkOpener = new RecordingLinkOpener();
        readonly FakeNowPlaying nowPlaying = new FakeNowPlaying();

        sealed class FakeNowPlaying : INowPlaying
        {
            public System.Action<PcTrack> Changed { get; private set; }

            public void Watch(System.Action<PcTrack> changed) => Changed = changed;
        }

        sealed class RecordingMediaKeys : IMediaKeySink
        {
            public readonly ConcurrentQueue<ushort> Pressed = new ConcurrentQueue<ushort>();

            public void Press(ushort key) => Pressed.Enqueue(key);
        }

        sealed class RecordingLinkOpener : ILinkOpener
        {
            public readonly ConcurrentQueue<string> Opened = new ConcurrentQueue<string>();
            public volatile bool Failing;
            public volatile bool Interactive = true;

            public bool DesktopInteractive => Interactive;

            public void Open(string url)
            {
                if (Failing) throw new System.ComponentModel.Win32Exception("no handler");
                Opened.Enqueue(url);
            }
        }

        async Task<Dictionary<string, object>> OpenUrlResult(long request)
        {
            while (true)
            {
                var message = await fakeSession.ReadAsync(10);
                if (message.Str("t") != "openUrlResult") continue;
                Expect(message.Number("request", 1, long.MaxValue) == request, "only the answer to request " + request + ", got " + Json.Write(message));
                return message;
            }
        }

        async Task ExpectOpenUrl(long request, object url, string error)
        {
            fakeSession.Write(Json.Message("openUrl", "request", request, "url", url));
            var result = await OpenUrlResult(request);
            Expect(result.Bool("ok") == (error == null) && result.Str("error") == error,
                "openUrl " + request + " to answer " + (error ?? "ok") + ", got " + Json.Write(result));
        }

        async Task CheckPcNowPlaying()
        {
            nowPlaying.Changed(new PcTrack { Title = "Night drive", Artist = "The Commuters", Playing = true, Art = "AQID" });
            var playing = await PcSent("what the PC plays", message => message.Str("t") == "pcPlaying" && message.ContainsKey("title"));
            Expect(playing.Str("title") == "Night drive" && playing.Str("artist") == "The Commuters" && playing.Bool("playing") && playing.Str("art") == "AQID",
                "the track the PC plays to reach the phone, got " + Json.Write(playing));
            nowPlaying.Changed(new PcTrack { Title = "Night drive", Artist = "The Commuters", Playing = true, Art = "AQID" });
            await PcSendsNo("pcPlaying", 500);
            nowPlaying.Changed(new PcTrack { Title = "Night drive", Artist = "The Commuters", Art = "AQID" });
            Expect(!(await PcSent("the paused track", message => message.Str("t") == "pcPlaying")).Bool("playing"), "a pause on the PC to reach the phone");
            nowPlaying.Changed(null);
            Expect(!(await PcSent("nothing playing", message => message.Str("t") == "pcPlaying")).ContainsKey("title"), "the end of the PC's media to reach the phone");
        }

        async Task FakePcRemote()
        {
            if (fake == null) await FakePair();
            await CheckPcNowPlaying();
            var keys = new[] { "playPause", "next", "previous", "volumeUp", "volumeDown", "mute" };
            foreach (var key in keys) fakeSession.Write(Json.Message("pcMediaKey", "key", key));
            await Until("the six media keys", () => mediaKeys.Pressed.Count == 6, 5);
            Expect(mediaKeys.Pressed.SequenceEqual(new ushort[] { 0xB3, 0xB0, 0xB1, 0xAF, 0xAE, 0xAD }), "each media key to reach the sink once, in order");

            fakeSession.Write(Json.Message("pcMediaKey", "key", "launchMissiles"));
            fakeSession.Write(Json.Message("pcMediaKey", "key", "PLAYPAUSE"));
            fakeSession.Write(Json.Message("pcMediaKey", "key", 1));
            fakeSession.Write(Json.Message("pcMediaKey", "key", null));
            fakeSession.Write(Json.Message("pcMediaKey"));
            await ExpectOpenUrl(1, "https://example.com/first", null);
            Expect(mediaKeys.Pressed.Count == 6, "unknown, wrongly cased, non-text and missing keys to be ignored");

            await Task.Delay(1100);
            for (var press = 0; press < 11; press++) fakeSession.Write(Json.Message("pcMediaKey", "key", "volumeUp"));
            await Until("ten more media keys", () => mediaKeys.Pressed.Count == 16, 5);
            await Task.Delay(400);
            Expect(mediaKeys.Pressed.Count == 16, "the 11th key within a second to be dropped, got " + (mediaKeys.Pressed.Count - 6) + " of 11");
            await Task.Delay(1100);
            fakeSession.Write(Json.Message("pcMediaKey", "key", "mute"));
            await Until("a key after the window", () => mediaKeys.Pressed.Count == 17, 5);

            PopupsOn(PopupKind.Errors);
            await Task.Delay(1100);
            var toastsBefore = toasts.Count;
            await ExpectOpenUrl(2, "HTTPS://Example.COM/a b?q=1", null);
            Expect(linkOpener.Opened.Count == 2 && linkOpener.Opened.Last() == "https://example.com/a%20b?q=1", "the normalised absolute URI to be opened, got " + linkOpener.Opened.Last());
            var toast = await Toasted("Opened a link from Fake phone", toastsBefore, 5);
            Expect(toast.Item2 == "example.com", "the toast to show the host only, got " + toast.Item2);

            await ExpectOpenUrl(3, "https://example.com/second", "busy");
            Expect(linkOpener.Opened.Count == 2, "a second link within a second to open nothing");

            var invalid = new object[]
            {
                "ftp://example.com/file", "file:///C:/Windows/win.ini", "javascript:alert(1)", "/relative/path", "example.com", "https:///nohost",
                "https://example.com/" + new string('a', 2049 - "https://example.com/".Length), "https://example.com/a\tb", "https://example.com/a\nb",
                "mailto:someone@example.com", "", 5
            };
            long next = 10;
            foreach (var url in invalid) await ExpectOpenUrl(next++, url, "invalid");
            var opened = linkOpener.Opened.Count;
            Expect(opened == 2, "the invalid links to open nothing");

            await Task.Delay(1100);
            link.SetDesktopState(true, false);
            try
            {
                await ExpectOpenUrl(next++, "https://example.com/locked", "locked");
                await ExpectOpenUrl(next++, "ftp://example.com/locked", "invalid");
            }
            finally
            {
                link.SetDesktopState(false, false);
            }
            Expect(linkOpener.Opened.Count == opened, "a locked PC to open nothing");

            await Task.Delay(1100);
            linkOpener.Interactive = false;
            try
            {
                await ExpectOpenUrl(next++, "https://example.com/not-interactive", "locked");
            }
            finally
            {
                linkOpener.Interactive = true;
            }
            Expect(linkOpener.Opened.Count == opened, "a desktop that is not the interactive one, with the lock flag clear, to open nothing");

            await Task.Delay(1100);
            await ExpectOpenUrl(next++, "https://example.com/before-lock", null);
            link.SetDesktopState(true, false);
            try
            {
                await ExpectOpenUrl(next++, "https://example.com/locked-in-the-slot", "locked");
            }
            finally
            {
                link.SetDesktopState(false, false);
            }
            Expect(linkOpener.Opened.Count == opened + 1, "a locked PC within a second of an open to answer locked, not busy, and open nothing");

            await Task.Delay(1100);
            linkOpener.Failing = true;
            try
            {
                await ExpectOpenUrl(next++, "https://example.com/fails", "failed");
            }
            finally
            {
                linkOpener.Failing = false;
            }
            await ExpectOpenUrl(next++, "https://example.com/after-failure", "busy");
            Expect(linkOpener.Opened.Count == opened + 1, "a failed open to open nothing and to keep the one-second slot");
            opened++;

            fakeSession.Write(Json.Message("openUrl", "request", 0, "url", "https://example.com/zero"));
            fakeSession.Write(Json.Message("openUrl", "request", -4, "url", "https://example.com/negative"));
            fakeSession.Write(Json.Message("openUrl", "request", "7", "url", "https://example.com/text"));
            fakeSession.Write(Json.Message("openUrl", "request", 1.5, "url", "https://example.com/fraction"));
            fakeSession.Write(Json.Message("openUrl", "url", "https://example.com/none"));
            await Task.Delay(1100);
            await ExpectOpenUrl(next++, "https://example.com/" + new string('a', 2048 - "https://example.com/".Length), null);
            await Task.Delay(1100);
            await ExpectOpenUrl(next++, "http://example.com/after", null);
            Expect(linkOpener.Opened.Count == opened + 2 && linkOpener.Opened.Last() == "http://example.com/after", "requests without a positive number to be ignored");
        }
    }
}
