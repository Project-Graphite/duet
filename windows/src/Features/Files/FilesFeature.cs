using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace Duet
{
    sealed class FilesFeature : Feature
    {
        public FilesFeature(PhoneLink link) : base(link)
        {
            link.On("fileOffer", OnFileOffer);
            link.FilesDropped += SendFiles;
            Storage = new StorageBrowser(link, Notify);
        }

        public StorageBrowser Storage { get; }

        public override string Title => "Files";
        public override string Glyph => "Folder";
        public override string Status => Link.OverRelay ? LinkText.NeedsLocal : Link.IsConnected ? "Ready" : null;

        public override IEnumerable<FeatureAction> TrayItems()
        {
            if (!Link.IsConnected || Link.OverRelay) yield break;
            yield return new FeatureAction("Send files…", ChooseFiles);
        }

        public override System.Windows.FrameworkElement CreateView() => new FilesView(Link, this);

        public override IEnumerable<PaletteEntry> Search(string query)
        {
            if (Link.OverRelay || string.IsNullOrWhiteSpace(query)) return Enumerable.Empty<PaletteEntry>();
            return Storage.Items.Where(item => item.DisplayName.IndexOf(query.Trim(), StringComparison.OrdinalIgnoreCase) >= 0).Take(8)
                .Select(item => new PaletteEntry(item.DisplayName, item.IsFolder ? "Folder" : item.SizeText, item.Glyph, () =>
                {
                    if (item.IsFolder) _ = Storage.Navigate(item.Path);
                    RequestOpen();
                })).ToList();
        }

        public override bool TakeFiles(string[] paths)
        {
            SendFiles(paths);
            return true;
        }

        public void ChooseFiles()
        {
            if (Link.OverRelay) return;
            var dialog = new Microsoft.Win32.OpenFileDialog { Multiselect = true, Title = "Send files to " + Link.Phone?.Name };
            if (dialog.ShowDialog() == true) SendFiles(dialog.FileNames);
        }

        void OnFileOffer(Dictionary<string, object> message)
        {
            if (Link.OverRelay) return;
            var phone = Link.Phone;
            var route = Link.Route;
            var name = message.Str("name") ?? "file";
            var size = message.TryGetValue("size", out var given) && (given is int || given is long) ? Convert.ToInt64(given) : -1;
            if (size < 0) return;
            ReportDone("Receiving from " + phone.Name + "…", name);
            Task.Run(() => FileTransfer.Fetch(phone, Link.PcId, route, message.Str("id"), name, size)).ContinueWith(fetched => Link.OnUi(() =>
            {
                if (fetched.IsFaulted)
                {
                    Log.Write("file fetch: " + Log.Describe(fetched.Exception));
                    ReportError("Could not receive " + name, fetched.Exception.GetBaseException().Message);
                }
                else ReportDone("Received from " + phone.Name, Path.GetFileName(fetched.Result) + " is in Downloads\\Duet.", fetched.Result);
            }));
        }

        public void SendFiles(IEnumerable<string> paths)
        {
            if (Link.OverRelay)
            {
                ReportError("Could not send files", LinkText.NeedsLocal);
                return;
            }
            if (!Link.IsConnected)
            {
                ReportError("Could not send files", "Your phone isn't connected to Duet right now.");
                return;
            }
            var phone = Link.Phone;
            var route = Link.Route;
            var files = paths.Where(File.Exists).ToList();
            if (files.Count == 0) return;
            ReportDone(files.Count == 1 ? "Sending " + Path.GetFileName(files[0]) + " to " + phone.Name + "…" : "Sending " + files.Count + " files to " + phone.Name + "…",
                route.Kind == RouteKind.Bluetooth ? "Files travel slowly over Bluetooth. Duet tells you when they're on your phone." : "Duet tells you when they're on your phone.");
            Task.Run(() =>
            {
                foreach (var file in files) FileTransfer.Send(phone, Link.PcId, route, file);
            }).ContinueWith(sent => Link.OnUi(() =>
            {
                if (sent.IsFaulted)
                {
                    Log.Write("file send: " + Log.Describe(sent.Exception));
                    ReportError("Could not send to " + phone.Name, sent.Exception.GetBaseException().Message);
                }
                else ReportDone("Sent to " + phone.Name, files.Count == 1 ? Path.GetFileName(files[0]) + " is in Downloads/Duet on your phone." : files.Count + " files are in Downloads/Duet on your phone.");
            }));
        }
    }
}
