using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace Duet
{
    sealed class FilesFeature : Feature
    {
        const int MaxTransfers = 20;

        public FilesFeature(PhoneLink link) : base(link)
        {
            link.On("fileOffer", OnFileOffer);
            link.FilesDropped += SendFiles;
            link.Forgotten += Transfers.Clear;
            Storage = new StorageBrowser(link, Notify);
        }

        public StorageBrowser Storage { get; }
        public List<Transfer> Transfers { get; } = new List<Transfer>();

        public override string Title => "Files";
        public override string Glyph => "Folder";
        public override string Status => Link.IsConnected ? "Ready" : null;

        public override IEnumerable<FeatureAction> TrayItems()
        {
            if (!Link.IsConnected) yield break;
            yield return new FeatureAction("Send files", ChooseFiles);
        }

        public override System.Windows.FrameworkElement CreateView() => new FilesView(Link, this);

        public override System.Windows.FrameworkElement CreateShelf() => new FilesShelf(Link, this);

        Transfer Track(string name, long size, bool incoming)
        {
            var transfer = new Transfer(name, size, incoming);
            Transfers.Insert(0, transfer);
            if (Transfers.Count > MaxTransfers) Transfers.RemoveAt(MaxTransfers);
            return transfer;
        }

        Action<long> Moved(Transfer transfer) => bytes =>
        {
            if (transfer.Moved(bytes)) Link.OnUi(Notify);
        };

        public override IEnumerable<PaletteEntry> Search(string query)
        {
            if (string.IsNullOrWhiteSpace(query)) return Enumerable.Empty<PaletteEntry>();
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
            var dialog = new Microsoft.Win32.OpenFileDialog { Multiselect = true, Title = "Send files to " + Link.Phone?.Name };
            if (dialog.ShowDialog() == true) SendFiles(dialog.FileNames);
        }

        void OnFileOffer(Dictionary<string, object> message)
        {
            if (!Link.IsConnected) return;
            var phone = Link.Phone;
            var name = message.Str("name") ?? "file";
            var size = message.TryGetValue("size", out var given) && (given is int || given is long) ? Convert.ToInt64(given) : -1;
            if (size < 0) return;
            var route = Link.TransferOpener(phone, "fileGet");
            var id = message.Str("id");
            var transfer = Track(name, size, true);
            ReportDone("Receiving from " + phone.Name + "…", name);
            Task.Run(() => FileTransfer.Fetch(phone, Link.PcId, route, id, name, size, Moved(transfer))).ContinueWith(fetched => Link.OnUi(() =>
            {
                transfer.Finish(fetched.IsFaulted ? null : fetched.Result, fetched.IsFaulted);
                if (fetched.IsFaulted)
                {
                    Log.Write("file fetch: " + Log.Describe(fetched.Exception));
                    ReportError("Could not receive " + name, fetched.Exception.GetBaseException().Message);
                }
                else
                {
                    Link.Send(Json.Message("fileReceived", "id", id));
                    ReportDone("Received from " + phone.Name, Path.GetFileName(fetched.Result) + " is in Downloads\\Duet.", fetched.Result);
                }
            }));
        }

        public void SendFiles(IEnumerable<string> paths)
        {
            if (!Link.IsConnected)
            {
                ReportError("Could not send files", "Your phone isn't connected to Duet right now.");
                return;
            }
            var phone = Link.Phone;
            var chosen = paths.ToList();
            var files = chosen.Where(File.Exists).ToList();
            var skipped = chosen.Where(Directory.Exists).Select(folder => Path.GetFileName(folder.TrimEnd('\\')) + ": Duet sends files, not folders.").ToList();
            if (files.Count == 0)
            {
                ReportError("Nothing to send", "Duet sends files, not folders.");
                return;
            }
            ReportDone(files.Count == 1 ? "Sending " + Path.GetFileName(files[0]) + " to " + phone.Name + "…" : "Sending " + files.Count + " files to " + phone.Name + "…",
                Link.OverBluetooth ? "Bluetooth transfers may take longer. Duet will notify you when the files arrive." : "Duet will notify you when the files arrive.");
            var route = Link.TransferOpener(phone, "filePut");
            var transfers = files.Select(file => Track(Path.GetFileName(file), new FileInfo(file).Length, false)).ToList();
            Notify();
            Task.Run(() =>
            {
                foreach (var file in files)
                {
                    var transfer = transfers[files.IndexOf(file)];
                    try
                    {
                        FileTransfer.Send(phone, Link.PcId, route, file, Moved(transfer));
                        transfer.Finish(file, false);
                        Link.OnUi(Notify);
                    }
                    catch (Exception error)
                    {
                        transfer.Finish(null, true);
                        Log.Write("file send: " + Log.Describe(error));
                        skipped.Add(files.Count == 1 ? error.GetBaseException().Message : Path.GetFileName(file) + ": " + error.GetBaseException().Message);
                        if (!(error is TransferRefused)) continue;
                        skipped.AddRange(files.Skip(files.IndexOf(file) + 1).Select(later => Path.GetFileName(later) + ": not sent."));
                        break;
                    }
                }
            }).ContinueWith(sent => Link.OnUi(() =>
            {
                foreach (var unsent in transfers.Where(transfer => transfer.Moving)) unsent.Finish(null, true);
                if (skipped.Count > 0) ReportError(files.Count == 1 && chosen.Count == 1 ? "Could not send to " + phone.Name : "Some files weren't sent to " + phone.Name, string.Join(" ", skipped.Take(3)) + (skipped.Count > 3 ? " " + (skipped.Count - 3) + " more weren't sent." : ""));
                else ReportDone("Sent to " + phone.Name, files.Count == 1 ? Path.GetFileName(files[0]) + " is in Downloads/Duet on your phone." : files.Count + " files are in Downloads/Duet on your phone.");
            }));
        }
    }
}
