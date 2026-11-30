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

        async Task ShareLinkToPc()
        {
            await WaitForPhoneToast(false);
            await phone.ShellAsync("am start -a android.intent.action.SEND -t text/plain --es android.intent.extra.TEXT 'see https://example.com/a_(b).' -n " + Phone.Package + "/.feature.pcremote.OpenOnPcActivity");
        }

        async Task PhonePcRemote()
        {
            await phone.LaunchAsync();
            await phone.WaitForAsync("the PC media widget", n => n.Text == "PC media", 20);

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
