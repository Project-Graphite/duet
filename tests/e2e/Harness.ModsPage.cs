using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;

namespace Duet.E2E
{
    sealed partial class Harness
    {
        async Task RenderMods(string name, Action<MainWindow> open)
        {
            layoutFailures.Clear();
            try
            {
                foreach (var theme in new[] { "dark", "light" })
                {
                    Design.Use(theme);
                    var window = new MainWindow(link, features);
                    try
                    {
                        Navigate(window, "Mods");
                        await Task.Delay(400);
                        open(window);
                        await Task.Delay(400);
                        foreach (var width in new double[] { 760, 1280, 2560 }) Snapshot(window, name + "-" + theme + "-" + width, width, width >= 2560 ? 1440 : width >= 1280 ? 800 : 768);
                        CheckLayout(window, name, theme);
                        if (theme == "light") continue;
                        foreach (var size in new[] { 90, 150 })
                        {
                            Design.UseInterfaceSize(size);
                            await Task.Delay(400);
                            Snapshot(window, name + "-size" + size, 1024, 768);
                            CheckLayout(window, name + " at " + size + "%", theme);
                            CheckLayout(window, name + " at 760 pixels and " + size + "%", theme, true);
                        }
                        Design.UseInterfaceSize(100);
                    }
                    finally
                    {
                        window.Close();
                    }
                }
            }
            finally
            {
                Design.UseInterfaceSize(100);
                Design.Use("dark");
            }
            ReportLayout();
        }

        static void Shortcut(MainWindow window, Key key)
        {
            using (var source = new HwndSource(new HwndSourceParameters("duet-mods-test") { ParentWindow = new IntPtr(-3) }))
                CurrentPage(window).RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, key) { RoutedEvent = Keyboard.PreviewKeyDownEvent });
        }

        static bool IsShown(MainWindow window, string name) => IsShown(OnPage<FrameworkElement>(window, name));

        static bool IsShown(FrameworkElement shown)
        {
            for (DependencyObject up = shown; up is FrameworkElement element && !(element is Window); up = element.Parent)
                if (element.Visibility != Visibility.Visible) return false;
            return true;
        }

        static void CheckNames(MainWindow window, string where)
        {
            var controls = Descendants<Control>(CurrentPage(window)).Where(control => (control is ButtonBase || control is TextBox || control is PasswordBox || control is ProgressBar) && IsShown(control)).ToList();
            Expect(controls.Count > 1, "controls to reach " + where + ", got " + controls.Count);
            foreach (var control in controls)
            {
                var peer = UIElementAutomationPeer.CreatePeerForElement(control);
                Expect(!string.IsNullOrEmpty(peer?.GetName()) && peer.GetName() != control.ToString(), "a name for a screen reader on " + control.GetType().Name + "#" + control.Name + " " + where);
                Expect(!(control is ButtonBase) || control.Focusable, control.Name + " to be reached with the keyboard " + where);
            }
        }

        async Task FakeModsPage()
        {
            if (fake == null) await FakePair();
            var feature = Of<ModsFeature>();
            var older = Path.Combine(Log.DataDir, "mods");
            feature.ClearResult();
            if (feature.Mods.Any(mod => mod.On)) foreach (var mod in feature.Mods.Where(mod => mod.On).ToList()) await SwitchMod(mod.Id, false);
            foreach (var folder in new[] { Path.Combine(older, "helper"), Path.Combine(older, "elsewhere"), Path.Combine(Workshop.Shared, Workshop.Id) }) await DeleteMod(folder);
            await Until("no mods", () => feature.Ready && feature.Mods.Length == 0, 10);
            if (agentsMod == null) await RenderMods("mods-empty", window => Expect(Descendants<ContentControl>(CurrentPage(window)).Any(control => Equals(control.Content, "No mods yet")), "the empty page to say so"));

            helper.Install();
            helper.Start();
            Workshop.Install(Path.Combine(Workshop.Shared, Workshop.Id), Workshop.Written());
            await SwitchMod("helper", true);
            await ModIs(Workshop.Id, "off");
            var view = new MainWindow(link, features);
            try
            {
                Navigate(view, "Mods");
                Expect(NavItems(view).Where(MainWindow.Leads).Select(Label).Contains("Mods"), "Mods in the menu on the left");
                CheckNames(view, "in the grid");
                var card = Card(view, "Workshop");
                Expect((string)OnCard(card, "Act").Content == "Switch on" && Descendants<TextBlock>(card).Any(text => text.Text == "Shows the jobs on the bench of the test and rings when one is done."), "a card with its sentence and one button");
                Click(OnCard(card, "Whole"));
                CheckNames(view, "on the page of a mod");
                string Texts(string panel) => string.Join(" | ", Descendants<TextBlock>(OnPage<FrameworkElement>(view, panel)).Select(text => text.Text));
                Expect(Texts("MayRows").StartsWith("Runs DuetE2E.exe. A program has all the rights of your account"), "the first line to say that it runs a program, got " + Texts("MayRows"));
                foreach (var right in new[] { "Your phone's name, battery level, charging status and connection details", "Media playing on your phone", "Send a file to your phone with your approval", "Code of the door" }) Expect(Texts("MayRows").Contains(right), "the page to say " + right + ", got " + Texts("MayRows"));
                Expect(Texts("BringsRows").Contains("Jobs") && Texts("BringsRows").Contains("Sharpen"), "what it brings, got " + Texts("BringsRows"));
                Expect(OnPage<TextBlock>(view, "FromText").Text == "Your own mod, from a folder on this PC" && OnPage<TextBlock>(view, "VersionText").Text == "Version 1.2.0 · Duet E2E" && !IsShown(view, "HomeButton") && IsShown(view, "FolderButton"), "where it comes from, got " + Texts("Origin"));
                Expect(IsShown(view, "OnButton") && !IsShown(view, "OffButton"), "the question before it is on");
                Click(OnPage<Button>(view, "OnButton"));
                await ModIs(Workshop.Id, "ready");
                await Until("the page to follow", () => !IsShown(view, "OnButton") && IsShown(view, "OffButton") && ModState(view) == "The bench is clear", 5);
                Expect(ModsOnInDuet().SequenceEqual(new[] { "helper", Workshop.Id }), "both mods on");

                var fields = Descendants<TextBox>(OnPage<Panel>(view, "Fields")).ToList();
                Expect(!OnPage<Button>(view, "SaveButton").IsEnabled && Descendants<PasswordBox>(OnPage<Panel>(view, "Fields")).Count() == 1, "nothing to save at first, and a secret hidden while it is written");
                fields[0].Text = "Sam";
                fields[1].Text = "Saw\r\nPlane";
                await ModIs(Workshop.Id, "ready");
                Click(OnPage<Button>(view, "SaveButton"));
                Dictionary<string, object> Settings() => Workshop.Heard().Last(said => said.Str("t") == "settings" || said.Str("t") == "hello")["settings"] as Dictionary<string, object>;
                await Until("the settings to reach the mod", () => Settings().Str("owner") == "Sam" && Json.Write(Settings()["tools"]).Contains("Plane"), 5);
                await Until("nothing left to save", () => !OnPage<Button>(view, "SaveButton").IsEnabled, 5);
                Flip(Descendants<ToggleButton>(OnPage<Panel>(view, "Fields")).Single(), true);
                await Until("the switch to be saved at once", () => Settings().Bool("loud"), 5);

                Shortcut(view, Key.Escape);
                Expect(IsShown(view, "Shelf") && !IsShown(view, "Within") && CardState(Card(view, "Workshop")) == "The bench is clear" && (string)OnCard(Card(view, "Workshop"), "Act").Content == "Open", "Escape to lead back to the mods, got " + CardState(Card(view, "Workshop")));
            }
            finally
            {
                view.Close();
            }
            await RenderMods("mods-three", window => Expect(Descendants<ModCard>(CurrentPage(window)).Count() >= 3, "three mods"));
            await RenderMods("mod-on", window => Click(OnCard(Card(window, "Workshop"), "Whole")));
            await SwitchMod(Workshop.Id, false);
            await RenderMods("mod-asks", window => Click(OnCard(Card(window, "Workshop"), "Act")));
            await RenderMods("mods-find", window => Click(OnPage<Button>(window, "GitHubButton")));

            view = new MainWindow(link, features);
            try
            {
                Navigate(view, "Mods");
                await SwitchMod(Workshop.Id, true);
                Click(OnCard(Card(view, "Workshop"), "Whole"));
                var changed = Workshop.Written();
                changed["does"] = new[] { "*" };
                File.WriteAllText(Path.Combine(Workshop.Shared, Workshop.Id, "mod.json"), Json.Write(changed));
                await Until("a mod that changed to ask again", () => ModState(view)?.StartsWith("Workshop changed.") == true && IsShown(view, "OnButton"), 10);
                Expect(Descendants<TextBlock>(OnPage<Panel>(view, "MayRows")).Any(text => text.Text == "Everything in Duet"), "the new right on the page");
                Click(OnPage<Button>(view, "RemoveButton"));
                Expect(IsShown(view, "RemoveConfirm") && OnPage<TextBlock>(view, "RemoveQuestion").Text.Contains("Its folder will stay"), "Remove to ask first");
                Click(OnPage<Button>(view, "RemoveNoButton"));
                Expect(!IsShown(view, "RemoveConfirm"), "Cancel to change nothing");
                Click(OnPage<Button>(view, "RemoveButton"));
                Flip(OnPage<ToggleButton>(view, "DataSwitch"), true);
                Click(OnPage<Button>(view, "RemoveYesButton"));
                await Until("the folder of a mod of your own to be named", () => feature.ResultLine == "Workshop. Off. Files remain in " + Path.Combine(Workshop.Shared, Workshop.Id) + ".", 10);
                Expect(!Directory.Exists(Path.Combine(Workshop.Shared, ".data", "personal", Workshop.Id)) && File.Exists(Path.Combine(Workshop.Shared, Workshop.Id, "mod.json")), "what it saved to be gone and its files to stay");
                await DeleteMod(Path.Combine(Workshop.Shared, Workshop.Id));
                await Until("the page of a mod that is gone to close", () => IsShown(view, "Shelf") && Descendants<ModCard>(CurrentPage(view)).All(one => System.Windows.Automation.AutomationProperties.GetName(OnCard(one, "Whole")) != "Workshop"), 10);

                Click(OnPage<Button>(view, "GitHubButton"));
                Expect(IsShown(view, "Finder") && !OnPage<Button>(view, "FindButton").IsEnabled, "the place for a link, with nothing to find yet");
                OnPage<TextBox>(view, "Address").Text = "one word";
                Click(OnPage<Button>(view, "FindButton"));
                await Until("a wrong address to be explained", () => IsShown(view, "FindTrouble") && OnPage<TextBlock>(view, "FindTrouble").Text == "Paste the address of a repository on GitHub, or owner/name", 5);
                Shortcut(view, Key.Escape);
                Expect(IsShown(view, "Shelf"), "Escape to leave Add from GitHub");

                var palette = (CommandPalette)Root(view).FindName("OverlayPalette");
                palette.Open();
                var results = (ListBox)((FrameworkElement)palette.Content).FindName("Results");
                ((TextBox)((FrameworkElement)palette.Content).FindName("Query")).Text = "lights";
                await Until("a key of a mod to come up in an open Ctrl+K once its app answers", () => PaletteRows(results).Contains("Lights"), 5);
                Expect(Selected(results) == "Lights", "the key to be selected, got " + Selected(results));
                palette.Press(Key.Enter);
                await Until("the key to reach the app", () => helper.Asked.Contains("shortcut lights"), 5);
            }
            finally
            {
                view.Close();
                await SwitchMod("helper", false);
                helper.Stop();
            }
        }
    }
}