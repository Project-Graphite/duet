using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Media;

namespace Duet
{
    partial class Settings
    {
        public string AppsPhone;
        public List<string> PinnedApps = new List<string>();
        public List<string> RecentApps = new List<string>();
    }

    sealed class PhoneApp : INotifyPropertyChanged
    {
        ImageSource icon;

        public PhoneApp(string package, string label, bool pinned, ImageSource icon)
        {
            Package = package;
            Label = label;
            Pinned = pinned;
            this.icon = icon;
        }

        public event PropertyChangedEventHandler PropertyChanged;

        public string Package { get; }

        public string Label { get; }

        public bool Pinned { get; }

        public ImageSource Icon
        {
            get => icon;
            set
            {
                icon = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Icon"));
            }
        }

        public override string ToString() => Pinned ? Label + ", pinned" : Label;
    }

    enum AppsNeed { Nothing, SameWiFi, NewerAndroid, Extras }

    sealed class AppsFeature : Feature
    {
        const int IconsPerRequest = 12;
        const int RecentLimit = 8;
        const int FirstAndroidWithWirelessDebugging = 30;
        static readonly Regex PackageName = new Regex(@"^[A-Za-z][A-Za-z0-9_]*(\.[A-Za-z0-9_]+)+\z");

        readonly WirelessScrcpy wireless;
        readonly PhoneRequests requests;
        readonly HashSet<string> opened = new HashSet<string>();
        readonly Dictionary<string, ImageSource> icons = new Dictionary<string, ImageSource>();
        readonly HashSet<string> asked = new HashSet<string>();
        List<PhoneApp> apps = new List<PhoneApp>();
        int sdk;
        int loads;
        bool loadingIcons;

        public AppsFeature(PhoneLink link, WirelessScrcpy wireless, Action openPhonePage) : base(link)
        {
            this.wireless = wireless;
            OpenPhonePage = openPhonePage;
            requests = new PhoneRequests(link, "appListResult", "appIconsResult");
            link.On("appsChanged", message =>
            {
                if (Link.Settings.AppsPhone != Link.Phone.Id)
                {
                    Link.Settings.AppsPhone = Link.Phone.Id;
                    Link.Settings.Save();
                }
                asked.Clear();
                _ = Load();
            });
            link.SessionEnding += () => CloseAll();
            link.SessionClosed += () => CloseAll();
            link.PcAway += () => CloseAll();
            link.Forgotten += Forget;
        }

        public Action OpenPhonePage { get; }
        public bool Loading { get; private set; }
        public int Revision { get; private set; }
        public int Count => apps.Count;

        public override string Title => "Apps";
        public override string Glyph => "Apps";
        public override bool Offered => Link.Phone != null && Link.Settings.AppsPhone == Link.Phone.Id;
        public override bool Active => opened.Any(wireless.IsOwnedBy);
        public override bool HoldsRoute => Active;

        public override System.Windows.FrameworkElement CreateView() => new AppsView(Link, this);

        public AppsNeed Need => !Link.IsConnected ? AppsNeed.Nothing
            : Link.Route?.Kind != RouteKind.WiFi ? AppsNeed.SameWiFi
            : sdk > 0 && sdk < FirstAndroidWithWirelessDebugging ? AppsNeed.NewerAndroid
            : Link.Grants?.SecureSettings == false ? AppsNeed.Extras
            : AppsNeed.Nothing;

        public string NeedText
        {
            get
            {
                var name = Link.Phone?.Name ?? "your phone";
                return Need == AppsNeed.SameWiFi ? "Connect " + name + " and this PC to the same Wi-Fi network to open apps."
                    : Need == AppsNeed.NewerAndroid ? "Apps need Android 11 or later on " + name + "."
                    : Need == AppsNeed.Extras ? "Apps need the Hands-free extras set up on " + name + "."
                    : null;
            }
        }

        public IEnumerable<PhoneApp> Matching(string query)
        {
            var recent = Link.Settings.RecentApps;
            return apps.Where(app => app.Label.IndexOf(query.Trim(), StringComparison.CurrentCultureIgnoreCase) >= 0)
                .OrderBy(app => app.Pinned ? -1 : recent.Contains(app.Package) ? recent.IndexOf(app.Package) : int.MaxValue);
        }

        public override IEnumerable<PaletteEntry> Search(string query)
        {
            if (!Offered || string.IsNullOrWhiteSpace(query)) return Enumerable.Empty<PaletteEntry>();
            return Matching(query).Select(app => new PaletteEntry(app.Label, "Opens in its own window", (Geometry)Design.Shared["Icon.Apps"], () => Open(app)));
        }

        async Task Load()
        {
            var current = ++loads;
            Loading = true;
            Notify();
            var reply = await requests.Ask(Json.Message("appList"));
            if (current != loads) return;
            Loading = false;
            if (reply != null)
            {
                sdk = reply.Int("sdk") ?? 0;
                apps = reply.List("apps")
                    .Select(app => new { Package = app.Str("package", 255), Label = Announce.Clean(app.Str("label")) })
                    .Where(app => app.Package != null && app.Label != null && PackageName.IsMatch(app.Package))
                    .Select(app => new PhoneApp(app.Package, app.Label, Link.Settings.PinnedApps.Contains(app.Package), icons.TryGetValue(app.Package, out var icon) ? icon : null))
                    .ToList();
                Revision++;
            }
            Notify();
        }

        public async void LoadIcons()
        {
            if (loadingIcons) return;
            loadingIcons = true;
            try
            {
                while (Link.IsConnected && !Link.SavingData)
                {
                    var batch = Matching("").Select(app => app.Package).Where(package => !asked.Contains(package) && !icons.ContainsKey(package)).Take(IconsPerRequest).ToArray();
                    if (batch.Length == 0) return;
                    asked.UnionWith(batch);
                    var reply = await requests.Ask(Json.Message("appIcons", "packages", batch));
                    if (reply == null || !(reply.TryGetValue("icons", out var sent) && sent is Dictionary<string, object> pictures))
                    {
                        asked.ExceptWith(batch);
                        return;
                    }
                    foreach (var package in batch.Where(pictures.ContainsKey))
                    {
                        try
                        {
                            icons[package] = await Images.Decode(Convert.FromBase64String(pictures.Str(package)), 96);
                        }
                        catch (Exception error) when (Images.Unreadable(error))
                        {
                            Log.Write("an app icon could not be read: " + Log.Describe(error));
                            continue;
                        }
                        var shown = apps.FirstOrDefault(app => app.Package == package);
                        if (shown != null) shown.Icon = icons[package];
                    }
                }
            }
            finally
            {
                loadingIcons = false;
            }
        }

        public void TogglePin(PhoneApp app)
        {
            var pinned = Link.Settings.PinnedApps;
            if (!pinned.Remove(app.Package)) pinned.Add(app.Package);
            Link.Settings.Save();
            apps[apps.FindIndex(known => known.Package == app.Package)] = new PhoneApp(app.Package, app.Label, pinned.Contains(app.Package), app.Icon);
            Revision++;
            Notify();
        }

        public async void Open(PhoneApp app)
        {
            if (wireless.IsOwnedBy(app.Package))
            {
                wireless.Focus(app.Package);
                return;
            }
            if (!Link.IsConnected || Need != AppsNeed.Nothing)
            {
                RequestOpen();
                return;
            }
            ClearResult();
            var recent = Link.Settings.RecentApps;
            recent.Remove(app.Package);
            recent.Insert(0, app.Package);
            if (recent.Count > RecentLimit) recent.RemoveRange(RecentLimit, recent.Count - RecentLimit);
            Link.Settings.Save();
            opened.Add(app.Package);
            Revision++;
            Notify();
            try
            {
                await wireless.Start(app.Package, new ScrcpyOptions { App = app.Package, Title = app.Label }, (failed, reason) =>
                {
                    Notify();
                    if (failed) ReportError(app.Label + " closed", WirelessScrcpy.Unauthorized(reason) ? WirelessScrcpy.NotAuthorized(Link.Phone?.Name ?? "your phone").Message : reason);
                });
            }
            catch (StreamFailure failure)
            {
                ReportError("Could not open " + app.Label, failure.Message);
            }
            Notify();
        }

        void CloseAll(bool sync = false)
        {
            foreach (var package in opened) wireless.Stop(package, sync);
            opened.Clear();
            Notify();
        }

        void Forget()
        {
            CloseAll();
            loads++;
            Loading = false;
            apps.Clear();
            icons.Clear();
            asked.Clear();
            sdk = 0;
            Link.Settings.AppsPhone = null;
            Link.Settings.PinnedApps.Clear();
            Link.Settings.RecentApps.Clear();
            Link.Settings.Save();
            Revision++;
            Notify();
        }

        public override void Shutdown() => CloseAll(true);
    }
}
