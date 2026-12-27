using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace Duet.E2E
{
    sealed partial class Harness
    {
        const string NeedsMods = "a run with -Mods, because only a debug build of the host reads a catalogue on this PC";

        readonly Dictionary<string, object> stock = new Dictionary<string, object>();
        UpdateServer shop;

        void OpenShop()
        {
            if (agentsMod == null) return;
            shop = new UpdateServer();
            ModsFeature.Elsewhere["catalogues"] = new object[] { new { id = "graphite", name = "Project Graphite", address = shop.Url("127.0.0.1", "/catalogue.json") } };
            ModsFeature.Elsewhere["github"] = shop.Url("127.0.0.1", "");
            Offer("agents", Json.Read(File.ReadAllText(Path.Combine(agentsMod, "mod.json"))), Path.Combine(agentsMod, "graphite-agents.exe"), "widgets", "pages", "notices");
        }

        static string Sha256(byte[] file)
        {
            using (var sha = SHA256.Create()) return string.Concat(sha.ComputeHash(file).Select(one => one.ToString("x2")));
        }

        Dictionary<string, object> Offer(string id, Dictionary<string, object> written, string program, params string[] shows)
        {
            var zip = Workshop.Pack(written, program);
            var path = "/" + id + "-" + written.Str("version") + ".zip";
            shop.Files[path] = zip;
            var entry = Json.Named("id", id, "sha256", Sha256(zip), "size", zip.Length, "address", shop.Url("127.0.0.1", path), "platforms", new[] { "windows" }, "needs", new string[0], "shows", shows,
                "asks", Json.Named("runs", true, "reads", Mod.Texts(written, "reads").ToArray(), "does", Mod.Texts(written, "does").ToArray(), "secrets", written.List("settings").Where(setting => setting.Str("ask") == "secret").Select(setting => setting.Str("key")).ToArray()));
            foreach (var same in new[] { "name", "about", "icon", "version", "author", "homepage" }.Where(written.ContainsKey)) entry[same] = written[same];
            Stock(id, entry);
            return entry;
        }

        void Stock(string id, Dictionary<string, object> entry)
        {
            stock[id] = entry;
            shop.Files["/catalogue.json"] = Encoding.UTF8.GetBytes(Json.Write(new { format = 1, mods = stock.Values }));
        }

        async Task LookForMods()
        {
            var answer = await Of<ModsFeature>().LookForOffers();
            Expect(answer.Error == null, "the catalogue to be read, got " + answer.Error);
        }

        async Task FakeModsGet()
        {
            Expect(agentsMod != null, NeedsMods);
            if (fake == null) await FakePair();
            var feature = Of<ModsFeature>();
            var got = Path.Combine(Workshop.Shared, ".got", Workshop.Id);
            var personal = Path.Combine(Workshop.Shared, Workshop.Id);
            await DeleteMod(personal);
            await Until("no Workshop of our own", () => feature.Ready && feature.Mods.All(mod => mod.Id != Workshop.Id), 10);
            var wrong = Offer("wrong", Workshop.Written(), Workshop.Program, "keys");
            wrong["name"] = "Wrong bench";
            wrong["sha256"] = new string('0', 64);
            Stock("wrong", wrong);
            var greedy = Offer("greedy", Workshop.Written(), Workshop.Program, "keys");
            greedy["name"] = "Greedy bench";
            greedy["asks"] = Json.Named("runs", true, "reads", new string[0], "does", new[] { "open" }, "secrets", new[] { "code" });
            Stock("greedy", greedy);
            var penguin = Offer("penguin", Workshop.Written(), Workshop.Program, "keys");
            penguin["name"] = "Penguin bench";
            penguin["platforms"] = new[] { "linux" };
            Stock("penguin", penguin);
            Offer(Workshop.Id, Workshop.Written(), Workshop.Program, "keys", "widgets", "pages", "notices");
            var window = new MainWindow(link, features);
            try
            {
                Navigate(window, "Mods");
                await Until("what can be added", () => Descendants<ModCard>(OnPage<Panel>(window, "More")).Count() == 5, 10);
                CheckNames(window, "with offers");
                Expect(CardState(Card(window, "Penguin bench")) == "Works only on Linux" && OnCard(Card(window, "Penguin bench"), "Act").Visibility == Visibility.Collapsed, "a mod for another system to say so, got " + CardState(Card(window, "Penguin bench")));
                foreach (var refused in new[] { Tuple.Create("Wrong bench", "is not the file that was published"), Tuple.Create("Greedy bench", "asks for more") })
                {
                    feature.ClearResult();
                    Click(OnCard(Card(window, refused.Item1), "Act"));
                    await Until(refused.Item1 + " to be refused", () => feature.ResultFailed, 20);
                    Expect(feature.ResultLine.Contains(refused.Item2) && feature.Mods.All(mod => mod.Id != "wrong" && mod.Id != "greedy"), "the reason in the host's words, got " + feature.ResultLine);
                }
                feature.ClearResult();

                shop.ChunkDelay = 20;
                Click(OnCard(Card(window, "Workshop"), "Act"));
                await Until("the way of a download", () => feature.Progress(Workshop.Id) > 0 && (string)OnCard(Card(window, "Workshop"), "Act").Content == "Cancel", 10);
                Click(OnCard(Card(window, "Workshop"), "Act"));
                await Until("a cancelled download to stop", () => !feature.IsGetting(Workshop.Id), 10);
                Expect(!feature.ResultFailed && feature.Mods.All(mod => mod.Id != Workshop.Id), "a download the person cancelled to be no error, got " + feature.ResultLine);
                shop.ChunkDelay = 0;

                Click(OnCard(Card(window, "Workshop"), "Whole"));
                CheckNames(window, "on the page of an offer");
                var may = string.Join(" | ", Descendants<TextBlock>(OnPage<Panel>(window, "MayRows")).Select(text => text.Text));
                Expect(may.Contains("Runs a program") && may.Contains("What plays on your phone") && may.Contains("Ring your phone") && may.EndsWith(" | Code") && !IsShown(window, "Unknown"), "what the offer may do before it is added, got " + may);
                Expect(OnPage<TextBlock>(window, "FromText").Text == "The mods of Project Graphite" && OnPage<TextBlock>(window, "VersionText").Text.StartsWith("Version 1.2.0 · Duet E2E · "), "where the offer comes from, got " + OnPage<TextBlock>(window, "VersionText").Text);
                Click(OnPage<Button>(window, "AddButton"));
                await Until("the mod to be there with the question", () => feature.Mods.Any(mod => mod.Id == Workshop.Id && !mod.On) && IsShown(window, "OnButton") && OnPage<Button>(window, "OnButton").IsEnabled, 20);
                Expect(ModsOnInDuet().All(id => id != Workshop.Id), "nothing to be on by itself");
                Click(OnPage<Button>(window, "OnButton"));
                await ModIs(Workshop.Id, "ready");

                Offer(Workshop.Id, Workshop.Written("1.3.0"), Workshop.Program, "keys", "widgets", "pages", "notices");
                await LookForMods();
                await Until("the new version", () => IsShown(window, "UpdateButton") && (string)OnPage<Button>(window, "UpdateButton").Content == "Update to 1.3.0", 5);
                Click(OnPage<Button>(window, "UpdateButton"));
                await Until("the update to run", () => feature.Mods.Single(mod => mod.Id == Workshop.Id) is Mod mod && mod.Version == "1.3.0" && mod.State == "ready" && mod.Newer == null, 20);
                var more = Workshop.Written("1.4.0");
                more["does"] = new[] { "*" };
                Offer(Workshop.Id, more, Workshop.Program, "keys", "widgets", "pages", "notices");
                await LookForMods();
                Shortcut(window, System.Windows.Input.Key.Escape);
                await Until("Update on the card", () => (string)OnCard(Card(window, "Workshop"), "Act").Content == "Update", 5);
                Click(OnCard(Card(window, "Workshop"), "Act"));
                await Until("an update that asks for more to wait for a yes", () => feature.Mods.Single(mod => mod.Id == Workshop.Id) is Mod mod && mod.Version == "1.4.0" && !mod.On && mod.State == "off", 20);

                shop.Files["/repos/ann/bench/releases/latest"] = Encoding.UTF8.GetBytes(Json.Write(new
                {
                    name = "A bench of Ann", tag_name = "v2.0.0",
                    assets = new[] { Workshop.Pack(Workshop.Written("2.0.0"), Workshop.Program) }.Select(zip =>
                    {
                        shop.Files["/ann.zip"] = zip;
                        return new { name = Workshop.Id + ".zip", size = zip.Length, digest = "sha256:" + Sha256(zip), browser_download_url = shop.Url("127.0.0.1", "/ann.zip") };
                    }).ToArray()
                }));
                Click(OnPage<Button>(window, "GitHubButton"));
                OnPage<TextBox>(window, "Address").Text = "https://github.com/ann/bench";
                Click(OnPage<Button>(window, "FindButton"));
                await Until("what the link brings, before anything is added", () => IsShown(window, "Within") && OnPage<TextBlock>(window, "FromText").Text == "github.com/ann/bench", 10);
                Expect(IsShown(window, "Unknown") && (string)OnPage<Button>(window, "AddButton").Content == "Replace" && feature.Mods.Single(mod => mod.Id == Workshop.Id).Source == "graphite", "a warning, and nothing replaced yet");
                await RenderFound();
                Click(OnPage<Button>(window, "AddButton"));
                await Until("the mod from GitHub in its place", () => feature.Mods.Single(mod => mod.Id == Workshop.Id) is Mod mod && mod.Source == "github.ann.bench" && mod.Version == "2.0.0" && !mod.On && IsShown(window, "OnButton"), 20);
                Expect(IsShown(window, "Unknown"), "the warning to stay beside the question");

                Click(OnPage<Button>(window, "RemoveButton"));
                Click(OnPage<Button>(window, "RemoveYesButton"));
                await Until("a mod that was removed to be gone and offered again", () => IsShown(window, "Shelf") && feature.Mods.All(mod => mod.Id != Workshop.Id) && !Directory.Exists(got) && Descendants<ModCard>(OnPage<Panel>(window, "More")).Any(card => System.Windows.Automation.AutomationProperties.GetName(OnCard(card, "Whole")) == "Workshop"), 10);

                shop.Files.TryRemove("/catalogue.json", out var catalogue);
                Navigate(window, "Home");
                Navigate(window, "Mods");
                await Until("a catalogue that cannot be read to be explained", () => IsShown(window, "Trouble"), 10);
                Expect(Descendants<ModCard>(OnPage<Panel>(window, "More")).Count() == 5, "the last catalogue to stay");
                shop.Files["/catalogue.json"] = catalogue;
            }
            finally
            {
                window.Close();
                foreach (var id in new[] { "wrong", "greedy", "penguin" }) stock.Remove(id);
                Offer(Workshop.Id, Workshop.Written(), Workshop.Program, "keys", "widgets", "pages", "notices");
            }
        }

        async Task RenderFound()
        {
            await RenderMods("mod-found", window =>
            {
                Click(OnPage<Button>(window, "GitHubButton"));
                OnPage<TextBox>(window, "Address").Text = "ann/bench";
                Click(OnPage<Button>(window, "FindButton"));
            });
        }
    }
}