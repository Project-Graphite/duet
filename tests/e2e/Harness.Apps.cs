using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Duet.E2E
{
    sealed partial class Harness
    {
        static readonly string[][] FakeInstalledApps =
        {
            new[] { "org.calendar", "Calendar" }, new[] { "org.camera", "Camera" }, new[] { "org.chat", "Chat" }, new[] { "org.clock", "Clock" },
            new[] { "org.files", "Files" }, new[] { "org.mail", "Mail" }, new[] { "org.maps", "Maps" }, new[] { "org.music", "Music and podcasts you follow" },
            new[] { "org.notes", "Notes" }, new[] { "org.photos", "Photos" }, new[] { "org.weather", "Weather" }, new[] { "bad name --no-window", "Not a package" }
        };

        static string FakeIcon(int index)
        {
            var drawing = new DrawingVisual();
            using (var context = drawing.RenderOpen())
                context.DrawRoundedRectangle(new SolidColorBrush(Color.FromRgb((byte)(60 + index * 47 % 190), (byte)(90 + index * 83 % 160), (byte)(120 + index * 29 % 130))), null, new Rect(0, 0, 96, 96), 22, 22);
            var bitmap = new RenderTargetBitmap(96, 96, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(drawing);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using (var stream = new MemoryStream())
            {
                encoder.Save(stream);
                return Convert.ToBase64String(stream.ToArray());
            }
        }

        async Task ServeAppList(int sdk)
        {
            fakeSession.Write(Json.Message("appsChanged"));
            var request = await PcSent("appList", message => message.Str("t") == "appList");
            fakeSession.Write(Json.Message("appListResult", "request", request.Int("request"), "sdk", sdk,
                "apps", FakeInstalledApps.Select(app => new Dictionary<string, object> { ["package"] = app[0], ["label"] = app[1] }).ToArray()));
        }

        async Task FakeApps()
        {
            var apps = Of<AppsFeature>();
            var screen = Of<ScreenFeature>();
            var window = new MainWindow(link, features);
            bool Listed() => NavItems(window).Any(item => Label(item) == "Apps" && MainWindow.Leads(item));
            PhoneApp App(string label) => apps.Matching("").Single(app => app.Label == label);
            Func<Dictionary<string, object>, bool> turnsOn = message => message.Str("t") == "wirelessDebugging" && message.Bool("on");
            Func<Dictionary<string, object>, bool> turnsOff = message => message.Str("t") == "wirelessDebugging" && !message.Bool("on");
            using (var engine = new FakeEngine(Path.Combine(Log.DataDir, "fake-engine-apps")))
            {
                try
                {
                    Expect(!Listed() && !apps.Offered && !apps.Search("mail").Any(), "no Apps tab for a phone that never mentions apps");
                    fakeSession.Write(Grants(false, false, false, false, false));
                    await Until("grants without secureSettings", () => link.Grants != null && !link.Grants.SecureSettings, 5);
                    await ServeAppList(29);
                    await Until("the Apps tab", () => Listed() && apps.Count > 0, 5);
                    Expect(apps.Count == FakeInstalledApps.Length - 1, "a name that is not an Android package to be left out, got " + apps.Count);
                    Navigate(window, "Apps");
                    var view = (AppsView)CurrentPage(window);
                    Expect(apps.Need == AppsNeed.NewerAndroid && OnPage<TextBlock>(window, "BlockerText").Text == "Apps need Android 11 or later on Fake phone."
                        && OnPage<FrameworkElement>(window, "Gallery").Visibility == Visibility.Collapsed, "the Android version to be explained, got " + OnPage<TextBlock>(window, "BlockerText").Text);

                    await ServeAppList(36);
                    await Until("the extras to be what is missing", () => apps.Need == AppsNeed.Extras, 5);
                    var fix = OnPage<Button>(window, "BlockerButton");
                    Expect(OnPage<TextBlock>(window, "BlockerText").Text == "Apps need the Hands-free extras set up on Fake phone." && (string)fix.Content == "Set up extras", "the extras to be explained with a button");
                    apps.Open(App("Mail"));
                    Expect(!apps.Active && engine.ScrcpyCalls().Length == 0, "nothing to start while the extras are missing");
                    Click(fix);
                    Expect(CurrentPage(window) is ComposedPage, "the button to lead to the Phone page");
                    Navigate(window, "Apps");
                    view = (AppsView)CurrentPage(window);

                    fakeSession.Write(Grants(true, true, true, false, false));
                    await Until("grants with secureSettings", () => apps.Need == AppsNeed.Nothing, 5);
                    var list = OnPage<ListBox>(window, "Apps");
                    Expect(OnPage<FrameworkElement>(window, "Gallery").Visibility == Visibility.Visible && OnPage<FrameworkElement>(window, "Blocker").Visibility == Visibility.Collapsed && list.Items.Count == apps.Count, "the grid once apps can open");
                    var served = 0;
                    while (served < apps.Count)
                    {
                        var icons = await PcSent("appIcons", message => message.Str("t") == "appIcons");
                        var wanted = ((object[])icons["packages"]).Cast<string>().ToArray();
                        Expect(wanted.Length > 0 && wanted.Length <= 12, "icons to be asked for a few at a time, got " + wanted.Length);
                        fakeSession.Write(Json.Message("appIconsResult", "request", icons.Int("request"), "icons", wanted.ToDictionary(name => name, name => (object)FakeIcon(served++))));
                    }
                    await Until("the icons", () => apps.Matching("").All(app => app.Icon != null), 5);

                    var query = OnPage<TextBox>(window, "Query");
                    query.Text = "ma";
                    Expect(list.Items.Cast<PhoneApp>().Select(app => app.Label).SequenceEqual(new[] { "Mail", "Maps" }) && ((PhoneApp)list.SelectedItem).Label == "Mail", "the search to keep Mail and Maps with the first selected");
                    query.Text = "zzz";
                    Expect(list.Items.Count == 0 && OnPage<FrameworkElement>(window, "Nothing").Visibility == Visibility.Visible, "a line when nothing matches");
                    query.Text = "";

                    list.SelectedItem = list.Items.Cast<PhoneApp>().Single(app => app.Label == "Notes");
                    Expect(view.Press(Key.P, ModifierKeys.Control), "Ctrl+P to pin the selected app");
                    Expect(((PhoneApp)list.Items[0]).Label == "Notes" && ((PhoneApp)list.Items[0]).Pinned && Settings.Load().PinnedApps.SequenceEqual(new[] { "org.notes" }), "a pinned app first and remembered");

                    screen.Method.Set("scrcpy");
                    engine.SetAdbMode("ok");
                    var adbMark = engine.AdbCalls().Length;
                    list.SelectedItem = list.Items.Cast<PhoneApp>().Single(app => app.Label == "Mail");
                    Expect(view.Press(Key.Enter, ModifierKeys.None), "Enter to open the selected app");
                    var id = (await PcSent("wirelessDebugging on for an app", turnsOn)).Str("id");
                    fakeSession.Write(Json.Message("wirelessDebuggingState", "id", id, "on", true, "port", 37500));
                    await Until("scrcpy for Mail", () => engine.ScrcpyCalls().Length == 1, 5);
                    var call = engine.ScrcpyCalls()[0];
                    Expect(Regex.IsMatch(call, "^" + Adb.ServerPort + @"\|-s 127\.0\.0\.1:37500 --new-display --flex-display --display-ime-policy=local --no-audio --start-app=org\.mail --port=272\d\d --window-title=Mail$"),
                        "an app on its own display without the phone's sound, got " + call);
                    Expect(apps.Active && Settings.Load().RecentApps.SequenceEqual(new[] { "org.mail" }) && ((PhoneApp)list.Items[1]).Label == "Mail", "the opened app after the pinned one");

                    apps.Open(App("Maps"));
                    await Until("scrcpy for Maps", () => engine.ScrcpyCalls().Length == 2, 5);
                    apps.Open(App("Mail"));
                    await PcSendsNo("wirelessDebugging", 1500);
                    Expect(engine.ScrcpyCalls().Length == 2 && engine.ScrcpyCalls()[1].Contains("-s 127.0.0.1:37500") && engine.ScrcpyCalls()[1].Contains("--start-app=org.maps"),
                        "a second app on the same connection and no second window for Mail, got " + string.Join(" ; ", engine.ScrcpyCalls()));
                    Expect(engine.ScrcpyCalls().Select(line => Regex.Match(line, @"--port=(\d+)").Groups[1].Value).Distinct().Count() == 2, "each app window on its own local port");
                    Expect(engine.AdbCalls().Skip(adbMark).Count(line => line.Contains("|connect ")) == 1, "one adb connect for all of them");

                    screen.Start();
                    await PcState("screenState", "on");
                    await Until("scrcpy for the screen beside the apps", () => engine.ScrcpyCalls().Length == 3, 5);
                    Expect(!engine.ScrcpyCalls()[2].Contains("--new-display"), "the phone's screen mirrored beside the apps");

                    engine.CloseApp("org.maps", 2, "ERROR: the fake app window crashed");
                    await Until("the crash to be reported", () => apps.ResultLine != null, 5);
                    Expect(apps.ResultLine == "Maps closed. ERROR: the fake app window crashed" && apps.Active && screen.State == StreamState.On, "one crashed window to leave the others, got " + apps.ResultLine);
                    screen.Stop();
                    await PcSendsNo("wirelessDebugging", 1500);
                    Expect(!engine.AdbCalls().Skip(adbMark).Any(line => line.Contains("|disconnect ")), "wireless debugging to stay while an app window is open");
                    engine.CloseApp("org.mail");
                    var off = await PcSent("wirelessDebugging off after the last window", turnsOff);
                    Expect(off.Str("id") == id, "the same request to be ended");
                    await Until("adb disconnect after the last window", () => engine.AdbCalls().Skip(adbMark).Any(line => line == Adb.ServerPort + "|disconnect 127.0.0.1:37500"), 5);
                    await Until("no open app", () => !apps.Active, 5);
                    File.Delete(Path.Combine(engine.Dir, "scrcpy-exit-org.mail.txt"));
                    File.Delete(Path.Combine(engine.Dir, "scrcpy-exit-org.maps.txt"));

                    var palette = (CommandPalette)Root(window).FindName("OverlayPalette");
                    palette.Open();
                    ((TextBox)((FrameworkElement)palette.Content).FindName("Query")).Text = "map";
                    var found = ((ListBox)((FrameworkElement)palette.Content).FindName("Results")).Items.Cast<PaletteRow>().Where(row => row.Entry != null).ToList();
                    Expect(found.Any(row => row.Title == "Maps" && row.Detail == "Opens in its own window"), "Ctrl+K to find an app by name, got " + string.Join(", ", found.Select(row => row.ToString())));
                    ((TextBox)((FrameworkElement)palette.Content).FindName("Query")).Text = "maps";
                    palette.Press(Key.Enter);
                    id = (await PcSent("wirelessDebugging on from the palette", turnsOn)).Str("id");
                    fakeSession.Write(Json.Message("wirelessDebuggingState", "id", id, "on", true, "port", 37501));
                    await Until("scrcpy from the palette", () => engine.ScrcpyCalls().Length == 4, 5);
                    PcLocks();
                    await PcSent("wirelessDebugging off when the PC locks", turnsOff);
                    Expect(!apps.Active, "app windows closed when the PC locks");

                    apps.Open(App("Mail"));
                    id = (await PcSent("wirelessDebugging on before the connection drops", turnsOn)).Str("id");
                    fakeSession.Write(Json.Message("wirelessDebuggingState", "id", id, "on", true, "port", 37502));
                    await Until("scrcpy before the connection drops", () => engine.ScrcpyCalls().Length == 5, 5);
                    await AcceptFakeReconnect();
                    Expect(!apps.Active, "app windows closed when the connection drops");
                    await Until("adb disconnect after the drop", () => engine.AdbCalls().Any(line => line == Adb.ServerPort + "|disconnect 127.0.0.1:37502"), 5);

                    link.LimitFeatures(true);
                    link.SelectFeature("apps", false);
                    Expect(!Listed(), "no Apps tab while Apps is switched off");
                    link.SelectFeature("apps", true);
                    link.LimitFeatures(false);
                    Expect(Listed(), "the Apps tab back once Apps is on");

                    if (renders != null)
                    {
                        fakeSession.Write(Grants(true, true, true, false, false));
                        await ServeAppList(36);
                        await Until("the list after switching Apps on again", () => apps.Need == AppsNeed.Nothing && !apps.Loading && apps.Matching("").All(app => app.Icon != null), 5);
                        foreach (var theme in new[] { "dark", "light" })
                        {
                            Design.Use(theme);
                            var rendered = new MainWindow(link, features);
                            try
                            {
                                Navigate(rendered, "Apps");
                                SnapshotWidths(rendered, "apps-" + theme);
                                CheckLayout(rendered, "Apps", theme);
                            }
                            finally
                            {
                                rendered.Close();
                            }
                        }
                        fakeSession.Write(Grants(false, false, false, false, false));
                        await Until("the extras to go missing", () => apps.Need == AppsNeed.Extras, 5);
                        var blocked = new MainWindow(link, features);
                        try
                        {
                            Navigate(blocked, "Apps");
                            Snapshot(blocked, "apps-extras-1024", 1024, 768);
                        }
                        finally
                        {
                            blocked.Close();
                        }
                        ReportLayout();
                    }
                }
                finally
                {
                    Design.Use("dark");
                    apps.Shutdown();
                    screen.Stop();
                    screen.Method.Set("duet");
                    screen.ClearResult();
                    apps.ClearResult();
                    link.LimitFeatures(false);
                    link.Settings.FeaturesChanged = 0;
                    link.Settings.AppsPhone = null;
                    link.Settings.PinnedApps.Clear();
                    link.Settings.RecentApps.Clear();
                    link.Settings.HandsFreePhones.Remove(FakePhone.Id);
                    link.Settings.Save();
                    window.Close();
                }
            }
        }
    }
}
