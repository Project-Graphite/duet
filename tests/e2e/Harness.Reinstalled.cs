using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace Duet.E2E
{
    sealed partial class Harness
    {
        CancellationTokenSource Announcing(Dictionary<string, object> message)
        {
            var stop = new CancellationTokenSource();
            Task.Run(async () =>
            {
                while (!stop.IsCancellationRequested)
                {
                    relay.Announce(message);
                    await Task.Delay(1000);
                }
            });
            return stop;
        }

        async Task LosePairedFake()
        {
            fakeSession.Dispose();
            fake.Dispose();
            await Until("the PC to lose the paired phone", () => link.State != LinkState.Connected, 10);
        }

        async Task FakeReinstalled()
        {
            var oldId = link.Phone.Id;
            await LosePairedFake();
            var own = System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces()
                .Where(adapter => adapter.NetworkInterfaceType != System.Net.NetworkInformation.NetworkInterfaceType.Loopback && adapter.OperationalStatus == System.Net.NetworkInformation.OperationalStatus.Up)
                .SelectMany(adapter => adapter.GetIPProperties().UnicastAddresses)
                .Select(unicast => unicast.Address)
                .FirstOrDefault(address => address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork);
            if (own != null)
            {
                link.Phone.Host = own.ToString();
                await Task.Delay(12000);
                Expect(!File.ReadAllLines(Path.Combine(Log.LogsDir, "duet.log")).Any(line => line.Contains("connect Wi-Fi " + own + ":")), "no direct connect to this PC's own address " + own);
            }
            PopupsOn(PopupKind.Connection);
            var mark = toasts.Count;
            var stranger = new FakePhone();
            using (var strangerAnnouncing = Announcing(stranger.AnnounceAs("other-fake-phone", "Other fake phone", "Other")))
            {
                await Until("the PC to hear the other phone", () => link.NearbyPhones.Any(nearby => nearby.Preferred.Id == "other-fake-phone"), 10);
                await Task.Delay(1500);
                Expect(!link.PhoneReinstalled, "a phone with a different name not to look like the paired phone reinstalled");

                var reinstalled = new FakePhone();
                using (var reinstalledAnnouncing = Announcing(reinstalled.AnnounceAs("fake-phone-reinstalled", "Fake phone", "Fake")))
                {
                    await Until("the PC to notice the paired phone reinstalled", () => link.PhoneReinstalled && link.ReinstalledAs?.Preferred.Id == "fake-phone-reinstalled", 10);
                    Expect(link.Phone.Id == oldId && File.ReadAllText(Path.Combine(Log.DataDir, "trust.json")).Contains("\"" + oldId + "\""), "an announce alone not to change the pairing");
                    await Toasted("Pair Fake phone again", mark, 5);
                    var window = new MainWindow(link, features);
                    try
                    {
                        var badge = (string)((ContentControl)Root(window).FindName("StatusBadge")).Content;
                        Expect(badge == "Reinstalled on the phone", "the header badge to say the phone was reinstalled, got " + badge);
                        Expect(OnPage<TextBlock>(window, "LinkTitle").Text == "Reinstalled on the phone" && OnPage<TextBlock>(window, "LinkText").Text == "Duet on Fake phone was reinstalled or reset, so it no longer knows this PC." && OnPage<Button>(window, "PairAgainButton").Visibility == Visibility.Visible && OnPage<Button>(window, "ConnectButton").Visibility != Visibility.Visible,
                            "the overview card to explain the reinstall with Pair again as its one action");
                        Snapshot(window, "70-reinstalled-overview");
                        await Task.Delay(3000);
                        Expect(toasts.Skip(mark).Count(t => t.Item1 == "Pair Fake phone again") == 1, "one toast for the reinstall");
                        Click(OnPage<Button>(window, "PairAgainButton"));
                        Expect(link.State == LinkState.Pairing && link.PairingWith?.Id == "fake-phone-reinstalled", "Pair again to start pairing with the reinstalled phone, state " + link.State);
                        Expect(CurrentPage(window) is PairPage, "the pair page while pairing again");
                        var session = await PairFake(reinstalled);
                        Snapshot(window, "71-reinstalled-paired-again");
                        Expect(link.Phone.Id == "fake-phone-reinstalled" && !File.ReadAllText(Path.Combine(Log.DataDir, "trust.json")).Contains("\"" + oldId + "\"") && !link.PhoneReinstalled,
                            "the reinstalled phone paired and the old pairing gone");
                        fake = reinstalled;
                        fakeSession = session;
                    }
                    finally
                    {
                        window.Close();
                    }
                    reinstalledAnnouncing.Cancel();
                }

                await LosePairedFake();
                var settings = new MainWindow(link, features);
                try
                {
                    Navigate(settings, "Settings");
                    Click(OnPage<Button>(settings, "PairOtherButton"));
                    Expect(CurrentPage(settings) is PairPage && link.AddingPhone, "Pair a different phone to open the pair page while the old pairing exists");
                    await Until("the other phone in the pair page's list", () => Descendants<TextBlock>(OnPage<StackPanel>(settings, "FoundList")).Any(text => text.Text == "Other fake phone"), 10);
                    Expect(!link.PhoneReinstalled, "a phone with a different name not to look like the paired phone reinstalled");
                    Snapshot(settings, "72-pair-another-while-paired");
                    Click(Descendants<Button>(OnPage<StackPanel>(settings, "FoundList")).First(button => System.Windows.Automation.AutomationProperties.GetName(button) == "Pair Other fake phone"));
                    var session = await PairFake(stranger);
                    Expect(link.Phone.Id == "other-fake-phone", "the other phone paired from the Add a phone page");
                    fake = stranger;
                    fakeSession = session;
                }
                finally
                {
                    settings.Close();
                }
                strangerAnnouncing.Cancel();
            }
        }
    }
}
