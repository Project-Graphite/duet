using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Shapes;

namespace Duet
{
    sealed class ModPage : Page
    {
        static string Titled(string name, string title, string content) =>
            "<TextBlock x:Name='" + name + "Title' Style='{DynamicResource Section}' Text='" + title + "' AutomationProperties.HeadingLevel='Level2'/><Border x:Name='" + name + "' Style='{DynamicResource Panel}' Margin='0,0,0,16'><StackPanel>" + content + "</StackPanel></Border>";

        static readonly string Layout = @"
<duet:PageColumn>
  <DockPanel Margin='0,0,0,16'>
    <Button x:Name='BackButton' DockPanel.Dock='Left' Style='{DynamicResource IconButton}' Margin='0,0,8,0' duet:Design.Glyph='{DynamicResource Icon.Back}' ToolTip='Back to Mods' AutomationProperties.Name='Back to Mods'/>
    <TextBlock x:Name='ModName' Style='{DynamicResource Headline}' VerticalAlignment='Center' TextWrapping='NoWrap' TextTrimming='CharacterEllipsis' AutomationProperties.HeadingLevel='Level1'/>
  </DockPanel>
  <Border Style='{DynamicResource Panel}' Margin='0,0,0,24'>
    <StackPanel>
      <DockPanel>
        <Border DockPanel.Dock='Left' Width='56' Height='56' CornerRadius='14' Background='{DynamicResource SurfaceOverlay}' VerticalAlignment='Top' Margin='0,0,16,0'><Viewbox Width='30' Height='30'><Path x:Name='ModGlyph' Style='{DynamicResource Icon}' Stroke='{DynamicResource Text}'/></Viewbox></Border>
        <StackPanel VerticalAlignment='Center'>
          <TextBlock x:Name='ModAbout' Style='{DynamicResource Body}'/>
          <DockPanel x:Name='StateRow' Margin='0,6,0,0'>
            <Ellipse x:Name='ModDot' DockPanel.Dock='Left' Width='6' Height='6' Margin='0,7,8,0' VerticalAlignment='Top'/>
            <TextBlock x:Name='ModState' Style='{DynamicResource Muted}' AutomationProperties.LiveSetting='Polite'/>
          </DockPanel>
        </StackPanel>
      </DockPanel>
      <ProgressBar x:Name='Progress' Style='{DynamicResource Progress}' Margin='0,16,0,0' AutomationProperties.Name='Download'/>
      <WrapPanel x:Name='Buttons' Margin='0,16,0,-8'>
        <Button x:Name='AddButton' Style='{DynamicResource AccentButton}' Margin='0,0,8,8'/>
        <Button x:Name='UpdateButton' Style='{DynamicResource AccentButton}' Margin='0,0,8,8'/>
        <Button x:Name='CancelButton' Style='{DynamicResource Button}' Margin='0,0,8,8'/>
        <Button x:Name='GetButton' Style='{DynamicResource Button}' Margin='0,0,8,8'/>
        <Button x:Name='AgainButton' Style='{DynamicResource Button}' Margin='0,0,8,8'/>
        <Button x:Name='OffButton' Style='{DynamicResource Button}' Margin='0,0,8,8'/>
      </WrapPanel>
    </StackPanel>
  </Border>
  <duet:SectionFlow>"
            + Titled("May", "What it may do", @"
      <StackPanel x:Name='MayRows'/>
      <Border x:Name='Unknown' Style='{DynamicResource Callout}' Margin='0,16,0,0'><TextBlock Style='{DynamicResource Body}' Text='Nobody at Project Graphite has looked at this mod. Add it only when you trust who made it.'/></Border>
      <Button x:Name='OnButton' Style='{DynamicResource AccentButton}' Margin='0,20,0,0' Content='Switch on'/>")
            + Titled("Brings", "What it brings", "<StackPanel x:Name='BringsRows'/><TextBlock x:Name='OlderPhone' Style='{DynamicResource Muted}' Margin='0,16,0,0' Text='Your phone needs a newer Duet to show more of it than its buttons.'/>")
            + Titled("Setup", "Settings", @"
      <TextBlock x:Name='Help' Style='{DynamicResource Muted}' Margin='0,0,0,16'/>
      <StackPanel x:Name='Fields'/>
      <Button x:Name='SaveButton' Style='{DynamicResource AccentButton}' Content='Save'/>")
            + Titled("Origin", "Where it comes from", @"
      <TextBlock x:Name='FromText' Style='{DynamicResource Body}'/>
      <TextBlock x:Name='VersionText' Style='{DynamicResource Muted}' Margin='0,2,0,0'/>
      <WrapPanel x:Name='OriginButtons' Margin='0,14,0,-8'>
        <Button x:Name='HomeButton' Style='{DynamicResource Button}' Margin='0,0,8,8' Content='Open its page'/>
        <Button x:Name='FolderButton' Style='{DynamicResource Button}' Margin='0,0,8,8' Content='Open its folder'/>
        <Button x:Name='RemoveButton' Style='{DynamicResource DangerButton}' Margin='0,0,8,8' Content='Remove'/>
      </WrapPanel>
      <StackPanel x:Name='RemoveConfirm' Margin='0,14,0,0'>
        <TextBlock x:Name='RemoveQuestion' Style='{DynamicResource Body}' Margin='0,0,0,12'/>
        <ToggleButton x:Name='DataSwitch' Style='{DynamicResource Switch}' Content='Delete its settings and what it saved too'/>
        <WrapPanel>
          <Button x:Name='RemoveYesButton' Style='{DynamicResource DangerButton}' Margin='0,0,8,0' Content='Remove'/>
          <Button x:Name='RemoveNoButton' Style='{DynamicResource Button}' Content='Cancel'/>
        </WrapPanel>
      </StackPanel>") + @"
  </duet:SectionFlow>
</duet:PageColumn>";

        readonly ModsFeature mods;
        readonly Action back;
        readonly Dictionary<string, Control> fields = new Dictionary<string, Control>();
        readonly HashSet<string> edited = new HashSet<string>();
        ModOffer found;
        string drawn;
        string formed;
        bool filling;
        bool removing;
        bool busy;

        public ModPage(PhoneLink link, ModsFeature mods, Action back) : base(link, new Feature[0], Layout)
        {
            this.mods = mods;
            this.back = back;
            On("BackButton", back);
            On("AddButton", Add);
            On("UpdateButton", () => _ = mods.Update(Mod));
            On("CancelButton", () => mods.Cancel(Mod?.Id ?? Offer.Id));
            On("GetButton", () => Process.Start(Mod.GetFrom));
            On("AgainButton", () => Do(mods.Check(Mod)));
            On("OffButton", () => Do(mods.Turn(Mod, false)));
            On("OnButton", () => Do(mods.Turn(Mod, true)));
            On("HomeButton", () => Process.Start(Mod == null ? Offer.Homepage : Mod.Homepage));
            On("FolderButton", () => Process.Start("explorer.exe", "\"" + Mod.Folder + "\""));
            On("SaveButton", Save);
            On("RemoveButton", () => Removing(true));
            On("RemoveNoButton", () => Removing(false));
            On("RemoveYesButton", Remove);
        }

        public string Shows { get; private set; }

        public bool IsFound => found != null;

        Mod Mod => Shows == null || Shows.Contains("/") ? null : mods.Mods.FirstOrDefault(mod => mod.Id == Shows);

        ModOffer Offer => found ?? (Shows?.Contains("/") == true ? mods.Offers.FirstOrDefault(offer => offer.Source + "/" + offer.Id == Shows) : null);

        public void Open(string name)
        {
            found = null;
            Start(name);
        }

        public void Open(ModOffer offer)
        {
            found = offer;
            Start(offer.Source + "/" + offer.Id);
        }

        void Start(string name)
        {
            Shows = name;
            drawn = formed = null;
            removing = false;
        }

        public void Close()
        {
            Shows = null;
            found = null;
        }

        public void Arrived(bool toAct)
        {
            Find<Button>("BackButton").BringIntoView();
            var next = !toAct ? null : Find<Button>("OnButton").IsVisible ? Find<Button>("OnButton") : fields.Values.FirstOrDefault(field => field.IsVisible);
            (next ?? Find<Button>("BackButton")).Focus();
        }

        async void Add()
        {
            var offer = Offer;
            var answer = await mods.Get(offer, mods.Replaces(offer));
            if (answer.Error == null && Shows == offer.Id) Arrived(true);
        }

        async void Do(Task<ModAnswer> work)
        {
            var name = Mod.Name;
            busy = true;
            Refresh();
            mods.Failed(name, await work);
            busy = false;
            Refresh();
        }

        void Removing(bool on)
        {
            removing = on;
            Find<ToggleButton>("DataSwitch").IsChecked = false;
            Refresh();
            Find<Button>(on ? "RemoveNoButton" : "RemoveButton").Focus();
        }

        async void Remove()
        {
            var mod = Mod;
            busy = true;
            Refresh();
            var answer = await mods.Remove(mod, Find<ToggleButton>("DataSwitch").IsChecked == true);
            busy = false;
            mods.Failed(mod.Name, answer);
            if (answer.Error == null)
            {
                var done = (Dictionary<string, object>)answer.Value;
                removing = false;
                mods.Done(mod.Name, mod.Personal ? "It is off. Its files are still in " + done.Str("folder") + "."
                    : done.Bool("gone") ? "Removed."
                    : "Removed from Duet. It is still on in " + string.Join(", ", Mod.Texts(done, "on_in")) + ".");
                if (!mod.Personal && Shows == mod.Id) back();
            }
            Refresh();
        }

        async void Save()
        {
            var mod = Mod;
            var values = edited.ToDictionary(key => key, key => fields[key] is PasswordBox secret ? secret.Password : ((TextBox)fields[key]).Text.Trim());
            var answer = await mods.Fill(mod, values.ToDictionary(value => value.Key, value => value.Value.Length == 0 ? null : (object)value.Value));
            mods.Failed(mod.Name, answer);
            if (answer.Error != null || Shows != mod.Id) return;
            foreach (var secret in fields.Values.OfType<PasswordBox>()) secret.Clear();
            edited.Clear();
            Refresh();
        }

        public override void Render()
        {
            if (Shows == null) return;
            var offer = Offer;
            if (offer != null && !mods.IsGetting(offer.Id) && mods.Mods.Any(one => one.Id == offer.Id && one.Source == offer.Source))
            {
                Open(offer.Id);
                offer = null;
            }
            var mod = Mod;
            if (mod == null && offer == null)
            {
                Dispatcher.BeginInvoke(back);
                return;
            }
            var id = mod?.Id ?? offer.Id;
            var name = mod?.Name ?? offer.Name;
            var progress = mods.Progress(id);
            var getting = progress != null || mods.IsGetting(id);
            var replaces = offer != null && mods.Replaces(offer);
            Text("ModName", name);
            Text("ModAbout", mod?.About ?? offer.About ?? "");
            Find<Path>("ModGlyph").Data = ModIcon.Of(mod?.Icon ?? offer.Icon);
            var state = getting ? mod == null ? "Adding…" : "Updating…"
                : mod != null ? mod.StateText
                : !string.IsNullOrEmpty(offer.Why) ? offer.Why
                : !mods.Allows(offer) ? "Your own mod " + id + " has this name. Remove its folder first"
                : replaces ? "Another mod with this name is here. This one takes its place"
                : null;
            Text("ModState", state ?? "");
            Show("StateRow", state != null);
            Find<Ellipse>("ModDot").SetResourceReference(Shape.FillProperty, mod == null || getting ? "TextMuted" : mod.Tone);
            Show("Progress", progress != null);
            Find<ProgressBar>("Progress").Value = progress ?? 0;

            Place("AddButton", mod == null && !getting && mods.Allows(offer), replaces ? "Replace" : "Add");
            Place("UpdateButton", mod?.Newer != null && !getting, "Update to " + mod?.Newer);
            Place("CancelButton", getting, "Cancel");
            Place("GetButton", mod?.State == "absent" && !string.IsNullOrEmpty(mod.GetFrom), "Get " + name);
            Place("AgainButton", mod?.On == true && !getting && (mod.State == "absent" || mod.State == "trouble" || mod.State == "setup"), "Try again");
            Place("OffButton", mod?.On == true && !mod.Coming, "Switch off");
            Show("Buttons", Find<Panel>("Buttons").Children.Cast<UIElement>().Any(button => button.Visibility == Visibility.Visible));

            Show("OnButton", mod != null && !mod.On && mod.State == "off" && !getting);
            Find<Button>("OnButton").IsEnabled = !busy && !string.IsNullOrEmpty(mod?.Fingerprint);
            Show("OlderPhone", mods.PhoneIsOlder);
            var shape = mod?.Shape ?? offer.Shape;
            if (shape != drawn)
            {
                drawn = shape;
                DrawRights(mod, offer);
                DrawBrings(mod, offer);
                DrawOrigin(mod, offer);
            }
            Show("RemoveConfirm", removing);
            Show("OriginButtons", !removing);
            Text("RemoveQuestion", mod?.Personal == true ? "Switch " + name + " off and take it out of Duet? Its folder stays, and you can delete it yourself." : "Remove " + name + "?");
            Find<Button>("RemoveYesButton").IsEnabled = !busy;
            RenderSetup(mod);
        }

        void Place(string button, bool visible, string label)
        {
            var one = Find<Button>(button);
            one.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
            one.Content = label;
            one.IsEnabled = !busy;
        }

        void Section(string name, bool visible)
        {
            Show(name + "Title", visible);
            Show(name, visible);
        }

        static string Sentence(string text) => text.Length == 0 ? text : char.ToUpperInvariant(text[0]) + text.Substring(1);

        TextBlock Line(string look, string text) => new TextBlock { Style = Look(look), Text = text, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 2) };

        void Row(string panel, string icon, params TextBlock[] lines)
        {
            var texts = new StackPanel();
            foreach (var line in lines) texts.Children.Add(line);
            var glyph = new Path { Style = Look("Icon"), Data = ModIcon.Of(icon), VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 0, 14, 0) };
            DockPanel.SetDock(glyph, Dock.Left);
            var rows = Find<Panel>(panel).Children;
            rows.Add(new DockPanel { Margin = new Thickness(0, rows.Count == 0 ? 0 : 14, 0, 0), Children = { glyph, texts } });
        }

        void Rights(string icon, string label, IEnumerable<string> rights)
        {
            var lines = rights.Select(right => Line("Body", Sentence(right))).ToList();
            if (lines.Count > 0) Row("MayRows", icon, new[] { Line("Muted", label) }.Concat(lines).ToArray());
        }

        void DrawRights(Mod mod, ModOffer offer)
        {
            Find<Panel>("MayRows").Children.Clear();
            var runs = mod != null ? mod.Runs : offer.Runs ? "Runs a program. A program has all the rights of your account" : offer.Ticket != null ? "You see what it may do after you add it, before you switch it on" : "Runs nothing";
            if (!string.IsNullOrEmpty(runs)) Row("MayRows", mod == null && offer.Ticket != null ? "eye" : "monitor", Line("Body", runs));
            Rights("eye", "It sees", mod?.Reads ?? offer.Reads.SelectMany(mods.Sees));
            Rights("touch", "It can", mod?.Does ?? offer.Does.SelectMany(mods.Can));
            Rights("lock", "It asks you for, and keeps in Windows' password store", mod?.Settings.Where(setting => setting.Str("ask") == "secret").Select(setting => setting.Str("title")) ?? offer.Secrets);
            Show("Unknown", (mod?.Source ?? offer.Source).StartsWith("github.", StringComparison.Ordinal));
            Section("May", !string.IsNullOrEmpty(runs));
        }

        void DrawBrings(Mod mod, ModOffer offer)
        {
            Find<Panel>("BringsRows").Children.Clear();
            if (mod != null)
            {
                foreach (var widget in mod.WidgetList) Row("BringsRows", widget.Str("icon") ?? mod.Icon, Line("Body", widget.Str("name")), Line("Muted", string.Join(". ", new[] { widget.Str("about"), widget.Bool("page") ? "A page and a widget on your phone" : "A widget on your phone" }.Where(text => !string.IsNullOrEmpty(text)))));
                foreach (var key in mod.Keys) Row("BringsRows", key.Icon, Line("Body", key.Title), Line("Muted", key.Tile ? "A button on your phone, in its quick settings and in Ctrl+K" : "A button on your phone and in Ctrl+K"));
            }
            else
            {
                var shows = offer.Shows.ToList();
                if (shows.Contains("pages")) Row("BringsRows", "phone", Line("Body", "A page on your phone"));
                if (shows.Contains("widgets")) Row("BringsRows", "dashboard", Line("Body", "Widgets on your phone"));
                if (shows.Contains("keys")) Row("BringsRows", "keyboard", Line("Body", "Buttons on your phone and in Ctrl+K"));
                if (shows.Contains("notices")) Row("BringsRows", "bell", Line("Body", "Notifications on your phone"));
            }
            Section("Brings", Find<Panel>("BringsRows").Children.Count > 0);
        }

        void DrawOrigin(Mod mod, ModOffer offer)
        {
            var source = mod?.Source ?? offer.Source;
            var version = mod?.Version ?? offer.Version;
            var author = mod?.Author ?? offer.Author;
            var homepage = mod?.Homepage ?? offer.Homepage;
            var parts = source.Split(new[] { '.' }, 3);
            Text("FromText", mod?.Personal == true ? "Your own mod, from a folder on this PC" : parts[0] == "github" ? "github.com/" + parts[1] + "/" + parts[2] : "The mods of Project Graphite");
            Text("VersionText", string.Join(" · ", new[] { string.IsNullOrEmpty(version) ? null : "Version " + version, author, mod == null && offer.Size > 0 ? StorageText(offer.Size) : null }.Where(part => !string.IsNullOrEmpty(part))));
            Show("VersionText", Find<TextBlock>("VersionText").Text.Length > 0);
            Find<Button>("HomeButton").Visibility = homepage?.StartsWith("https://", StringComparison.Ordinal) == true ? Visibility.Visible : Visibility.Collapsed;
            Find<Button>("FolderButton").Visibility = mod?.Personal == true ? Visibility.Visible : Visibility.Collapsed;
            Find<Button>("RemoveButton").Visibility = mod != null && !mod.Coming ? Visibility.Visible : Visibility.Collapsed;
        }

        static string StorageText(long bytes) => bytes >= 1024 * 1024 ? (bytes / 1048576.0).ToString("0.0") + " MB" : Math.Max(1, bytes / 1024) + " KB";

        void RenderSetup(Mod mod)
        {
            var settings = mod?.Settings.ToList() ?? new List<Dictionary<string, object>>();
            Section("Setup", settings.Count > 0);
            Text("Help", mod?.Help ?? "");
            Show("Help", !string.IsNullOrEmpty(mod?.Help));
            var form = mod?.Source + "/" + mod?.Id + Json.Write(settings.Select(setting => setting.Where(part => part.Key != "value" && part.Key != "set")));
            if (form != formed)
            {
                formed = form;
                fields.Clear();
                edited.Clear();
                Find<Panel>("Fields").Children.Clear();
                foreach (var setting in settings) AddField(setting);
            }
            filling = true;
            foreach (var setting in settings.Where(setting => !edited.Contains(setting.Str("key"))))
            {
                var field = fields[setting.Str("key")];
                if (field is ToggleButton toggle) toggle.IsChecked = setting.Bool("value");
                else if (field is TextBox text && text.Text != (setting.Str("value") ?? "")) text.Text = setting.Str("value") ?? "";
                else if (field is PasswordBox secret) AutomationProperties.SetHelpText(secret, setting.Bool("set") ? "Saved" : setting.Str("hint") ?? "");
                if (field.Tag is TextBlock note)
                {
                    note.Text = setting.Bool("set") ? "Saved. Write a new one to change it." : setting.Str("hint") ?? "";
                    note.Visibility = note.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
                }
            }
            filling = false;
            Show("SaveButton", fields.Values.Any(field => !(field is ToggleButton)));
            Find<Button>("SaveButton").IsEnabled = edited.Count > 0;
        }

        void AddField(Dictionary<string, object> setting)
        {
            var key = setting.Str("key");
            var title = setting.Str("title");
            var ask = setting.Str("ask");
            void Changed()
            {
                if (filling) return;
                edited.Add(key);
                Find<Button>("SaveButton").IsEnabled = true;
            }
            Control field;
            if (ask == "switch")
            {
                var toggle = new ToggleButton { Style = Look("Switch"), Content = title, Tag = setting.Str("hint"), Margin = new Thickness(0, 0, 0, 16) };
                toggle.Click += (s, e) => Do(mods.Fill(Mod, new Dictionary<string, object> { { key, toggle.IsChecked == true } }));
                field = toggle;
            }
            else if (ask == "secret")
            {
                var secret = new PasswordBox { Style = Look("Secret"), Tag = new TextBlock { Style = Look("Muted"), Margin = new Thickness(0, 4, 0, 0) } };
                secret.PasswordChanged += (s, e) => Changed();
                field = secret;
            }
            else
            {
                var text = new TextBox { Style = Look("Field"), Tag = setting.Str("hint") };
                if (ask == "lines")
                {
                    text.AcceptsReturn = true;
                    text.TextWrapping = TextWrapping.Wrap;
                    text.MinHeight = 96;
                    text.MaxHeight = 240;
                }
                text.TextChanged += (s, e) => Changed();
                field = text;
            }
            fields[key] = field;
            AutomationProperties.SetName(field, title);
            var panel = Find<Panel>("Fields");
            if (ask == "switch")
            {
                panel.Children.Add(field);
                return;
            }
            var labelled = new StackPanel { Margin = new Thickness(0, 0, 0, 16), Children = { new TextBlock { Style = Look("Body"), Text = title + (setting.Bool("needed") ? "" : " (optional)"), Margin = new Thickness(0, 0, 0, 6) }, field } };
            if (field.Tag is TextBlock note) labelled.Children.Add(note);
            panel.Children.Add(labelled);
        }
    }
}
