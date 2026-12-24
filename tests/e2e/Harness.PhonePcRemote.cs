using System.Linq;
using System.Threading.Tasks;

namespace Duet.E2E
{
    sealed partial class Harness
    {
        async Task WaitForPhoneToast(bool shown)
        {
            for (var tries = 0; tries < 20; tries++)
            {
                if ((await phone.ShellAsync("dumpsys window windows")).Contains("ty=TOAST") == shown) return;
                await Task.Delay(500);
            }
            throw new System.TimeoutException("waited 10 s for the phone to " + (shown ? "show" : "stop showing") + " a toast");
        }

        async Task StartShareToPc()
        {
            await WaitForPhoneToast(false);
            await phone.ShellAsync("am start -a android.intent.action.SEND -t text/plain --es android.intent.extra.TEXT 'see https://example.com/a_(b).' -n " + Phone.Package + "/.feature.pcremote.OpenOnPcActivity");
            await phone.WaitForAsync("the confirmation", n => n.Text.StartsWith("Open on ") && n.Text.EndsWith("?"), 15);
        }

        async Task ShareLinkToPc()
        {
            await StartShareToPc();
            await phone.TapAsync("Open");
        }

        async Task PhonePcRemote()
        {
            await PhoneHome();
            await phone.WaitForAsync("the PC media card", n => n.Text == "PC media", 20);
            nowPlaying.Changed(new PcTrack { Title = "Night drive", Artist = "The Commuters", Playing = true });
            await phone.WaitForAsync("the track the PC plays", n => n.Text == "Night drive", 10);
            await phone.WaitForAsync("its artist", n => n.Text == "The Commuters", 5);
            await SnapshotPhone("phone-home");
            nowPlaying.Changed(null);
            await phone.WaitForAsync("the PC media card without a track", n => n.Text == "PC media", 10);

            await phone.TapAsync("Volume");
            foreach (var button in new[] { "Play or pause", "Volume up" })
            {
                var before = mediaKeys.Pressed.Count;
                await phone.TapAsync(button);
                await Until("the \"" + button + "\" tap to reach the recording key sink", () => mediaKeys.Pressed.Count > before, 10);
                await Task.Delay(1000);
                Expect(mediaKeys.Pressed.Count == before + 1, "\"" + button + "\" to reach the PC once, got " + (mediaKeys.Pressed.Count - before));
            }
            Expect(mediaKeys.Pressed.Skip(mediaKeys.Pressed.Count - 2).SequenceEqual(new ushort[] { 0xB3, 0xAF }), "the phone's buttons to press play/pause and then volume up on the PC");

            await Task.Delay(1100);
            var opened = linkOpener.Opened.Count;
            await ShareLinkToPc();
            await WaitForPhoneToast(true);
            await Until("the shared link to reach the recording opener", () => linkOpener.Opened.Count == opened + 1, 10);
            Expect(linkOpener.Opened.Last() == "https://example.com/a_(b)", "the opened link to be https://example.com/a_(b), got " + linkOpener.Opened.Last());

            await Task.Delay(1100);
            await StartShareToPc();
            await phone.WaitForAsync("the link's host on the confirmation", n => n.Text == "example.com", 5);
            await Task.Delay(3000);
            Expect(linkOpener.Opened.Count == opened + 1, "a shared link that was not confirmed to open nothing");
            await phone.TapAsync("Cancel");
            await phone.WaitUntilGoneAsync("the confirmation", n => n.Text == "Cancel", 10);
            await Task.Delay(1000);
            Expect(linkOpener.Opened.Count == opened + 1, "a cancelled share to open nothing");

            await Task.Delay(1100);
            link.SetDesktopState(true, false);
            try
            {
                await ShareLinkToPc();
                await WaitForPhoneToast(true);
                await Task.Delay(500);
            }
            finally
            {
                link.SetDesktopState(false, false);
            }
            Expect(linkOpener.Opened.Count == opened + 1, "a locked PC to open nothing");
        }
    }
}
