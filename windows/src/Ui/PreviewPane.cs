using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Duet
{
    sealed class PreviewPane : Border
    {
        public const double MinimumWidth = 360;

        readonly PhoneLink link;
        readonly Grid split;
        readonly FrameworkElement list;
        readonly Action restoreFocus;
        readonly ContentControl body = new ContentControl { HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch };
        readonly TextBlock title = new TextBlock { TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
        readonly TextBlock status = new TextBlock { TextWrapping = TextWrapping.Wrap };
        readonly ProgressBar progress = new ProgressBar { Height = 4, Maximum = 1, BorderThickness = new Thickness(0), Margin = new Thickness(0, 8, 0, 8) };
        readonly Button download = Button("Download");
        readonly Button cancel = Button("Cancel");
        readonly FrameworkElement actions;
        readonly Panel bar;
        readonly StackPanel actionSlot = new StackPanel();
        PreviewFile file;
        PreviewPlayer player;
        string temporary;
        CancellationTokenSource loading;
        PairedPhone phone;
        long approvedSize;
        long pendingSize;
        bool shown;
        bool fullPicture;
        bool expanded;
        readonly Button expand = new Button { VerticalAlignment = VerticalAlignment.Center };

        public PreviewPane(PhoneLink link, Grid split, FrameworkElement list, Action restoreFocus, FrameworkElement actions = null, Panel bar = null)
        {
            this.link = link;
            this.split = split;
            this.list = list;
            this.restoreFocus = restoreFocus;
            this.actions = actions;
            this.bar = bar;
            Focusable = true;
            AutomationProperties.SetName(this, "Preview");
            SetResourceReference(StyleProperty, "Panel");
            title.SetResourceReference(StyleProperty, "BodyStrong");
            status.SetResourceReference(StyleProperty, "Muted");
            progress.SetResourceReference(Control.ForegroundProperty, "Accent");
            progress.SetResourceReference(Control.BackgroundProperty, "SurfaceOverlay");
            var close = new Button { VerticalAlignment = VerticalAlignment.Center, ToolTip = Design.Tip("Close preview", null) };
            close.SetResourceReference(StyleProperty, "IconButton");
            Design.SetGlyph(close, (Geometry)Design.Shared["Icon.Close"]);
            AutomationProperties.SetName(close, "Close preview");
            close.Click += (s, e) =>
            {
                Close();
                this.restoreFocus();
            };
            cancel.Click += (s, e) =>
            {
                StopLoading();
                ShowStatus("Download cancelled", allowRetry: true);
            };
            download.Click += (s, e) =>
            {
                approvedSize = pendingSize;
                Load(fullPicture);
            };
            expand.SetResourceReference(StyleProperty, "IconButton");
            expand.Click += (s, e) => Expand(!expanded);
            Expand(false);
            var header = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
            DockPanel.SetDock(close, Dock.Right);
            DockPanel.SetDock(expand, Dock.Right);
            header.Children.Add(close);
            header.Children.Add(expand);
            header.Children.Add(title);
            var buttons = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
            foreach (var button in new[] { download, cancel }) buttons.Children.Add(button);
            var content = new DockPanel();
            Add(content, header, Dock.Top);
            Add(content, actionSlot, Dock.Bottom);
            Add(content, buttons, Dock.Bottom);
            Add(content, status, Dock.Bottom);
            Add(content, progress, Dock.Bottom);
            content.Children.Add(body);
            Child = content;
            split.ColumnDefinitions.Add(new ColumnDefinition());
            split.ColumnDefinitions.Add(new ColumnDefinition());
            Grid.SetColumn(this, 1);
            split.Children.Add(this);
            split.SizeChanged += (s, e) => ArrangePanes();
            ArrangePanes();
        }

        public bool IsOpen => shown && file != null;
        public bool IsExpanded => expanded;
        public bool HidesList => list.Visibility == Visibility.Collapsed;
        public PreviewKind Kind { get; private set; }
        public bool Downloading => loading != null;
        public double DownloadProgress => progress.Value;
        public string StatusText => status.Text;
        public bool HasContent => body.Content != null;

        internal static Button Button(string text)
        {
            var button = new Button { Content = text, Margin = new Thickness(0, 0, 8, 0) };
            button.SetResourceReference(StyleProperty, "Button");
            return button;
        }

        static void Add(DockPanel panel, UIElement child, Dock dock)
        {
            DockPanel.SetDock(child, dock);
            panel.Children.Add(child);
        }

        void ArrangePanes()
        {
            var narrow = split.ActualWidth > 0 && split.ActualWidth < 720;
            var hideList = IsOpen && (narrow || expanded);
            var moveFocus = hideList && list.IsKeyboardFocusWithin;
            Visibility = IsOpen ? Visibility.Visible : Visibility.Collapsed;
            if (moveFocus) Focus();
            list.Visibility = hideList ? Visibility.Collapsed : Visibility.Visible;
            split.ColumnDefinitions[0].Width = hideList ? new GridLength(0) : new GridLength(1, GridUnitType.Star);
            split.ColumnDefinitions[1].Width = !IsOpen ? new GridLength(0) : hideList ? new GridLength(1, GridUnitType.Star) : new GridLength(Math.Max(MinimumWidth, split.ActualWidth * .4));
            Margin = new Thickness(hideList ? 0 : 12, 0, 0, 0);
            var home = IsOpen ? actionSlot : bar;
            if (actions != null && actions.Parent != home)
            {
                ((Panel)actions.Parent).Children.Remove(actions);
                home.Children.Add(actions);
            }
        }

        public void Select(PreviewFile next)
        {
            if (next == null && file == null || next != null && file?.Key == next.Key && ReferenceEquals(phone, link.Phone)) return;
            var returnFocus = next == null && IsKeyboardFocusWithin;
            ClearContent();
            file = next;
            phone = link.Phone;
            approvedSize = 0;
            pendingSize = 0;
            fullPicture = false;
            shown = next != null;
            if (next == null) Expand(false);
            ArrangePanes();
            if (returnFocus) restoreFocus();
            if (IsOpen)
            {
                title.Text = file.Name;
                title.ToolTip = file.Name;
                Load(false);
            }
        }

        public bool Toggle()
        {
            if (file == null) return false;
            if (IsOpen) Close();
            else
            {
                shown = true;
                ArrangePanes();
                Load(fullPicture);
            }
            return true;
        }

        public bool HandleKey(KeyEventArgs e, Action<int> move)
        {
            if (Keyboard.Modifiers != ModifierKeys.None) return false;
            if (e.Key == Key.Escape && IsOpen)
            {
                if (expanded) Expand(false);
                else Close();
                restoreFocus();
                return true;
            }
            if (e.Key == Key.Space && !(Keyboard.FocusedElement is System.Windows.Controls.Primitives.ButtonBase) && !(Keyboard.FocusedElement is Slider) && !(Keyboard.FocusedElement is TextBox) && Toggle())
            {
                if (!IsOpen) restoreFocus();
                return true;
            }
            if ((!IsKeyboardFocusWithin && !list.IsKeyboardFocusWithin) || Keyboard.FocusedElement is TextBox || Keyboard.FocusedElement is Slider) return false;
            if (e.Key == Key.Left || e.Key == Key.Up) move(-1);
            else if (e.Key == Key.Right || e.Key == Key.Down) move(1);
            else return false;
            return true;
        }

        public void Watch() => link.Forgotten += Close;

        public void Unwatch() => link.Forgotten -= Close;

        public void Close()
        {
            shown = false;
            Expand(false);
            ClearContent();
            ArrangePanes();
        }

        void Expand(bool on)
        {
            expanded = on;
            Design.SetGlyph(expand, Geometry.Parse(on ? "M9 4v5H4 M15 4v5h5 M9 20v-5H4 M15 20v-5h5" : "M4 9V4h5 M20 9V4h-5 M4 15v5h5 M20 15v5h-5"));
            expand.ToolTip = on ? "Back to the list" : "Expand preview";
            AutomationProperties.SetName(expand, (string)expand.ToolTip);
            if (IsOpen) ArrangePanes();
        }

        void StopLoading()
        {
            var previous = loading;
            loading = null;
            previous?.Cancel();
        }

        void ClearContent()
        {
            StopLoading();
            player?.Close();
            player = null;
            body.Content = null;
            VerticalAlignment = VerticalAlignment.Stretch;
            DiskCache.DeleteTemporaryPreview(temporary);
            temporary = null;
        }

        void ShowStatus(string text, bool busy = false, bool allowRetry = false)
        {
            status.Text = text ?? "";
            status.Visibility = string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
            progress.Visibility = cancel.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
            download.Visibility = allowRetry ? Visibility.Visible : Visibility.Collapsed;
        }

        void Confirm(long size)
        {
            pendingSize = size;
            ShowStatus("Download " + FileTransfer.FormatSize(size) + " to preview?", allowRetry: true);
        }

        async void Load(bool full)
        {
            var chosen = file;
            var paired = phone;
            if (chosen == null || paired == null) return;
            var upgrading = full && body.Content is PreviewPicture;
            if (!upgrading) ClearContent();
            else StopLoading();
            fullPicture = full;
            Kind = chosen.Kind;
            if (Kind == PreviewKind.Other && !chosen.Sniff)
            {
                ShowOther(chosen);
                return;
            }
            var thumbnail = chosen.HasThumbnail && !full;
            var path = chosen.Cached(paired.Id, thumbnail);
            if (path == null && !thumbnail && !chosen.PrefixOnly && chosen.Size > PreviewFile.Large && chosen.Size > approvedSize)
            {
                Confirm(chosen.Size);
                return;
            }
            using (var operation = new CancellationTokenSource())
            {
                loading = operation;
                progress.Value = 0;
                progress.IsIndeterminate = true;
                ShowStatus(path == null ? "Downloading…" : "Preparing preview…", busy: true);
                try
                {
                    if (path == null)
                    {
                        var size = approvedSize;
                        var reporter = new Progress<double>(value =>
                        {
                            if (loading != operation) return;
                            progress.IsIndeterminate = false;
                            progress.Value = value;
                        });
                        path = await Task.Run(() => chosen.Fetch(link, paired, thumbnail, size, operation.Token,
                            (done, total) => ((IProgress<double>)reporter).Report(total == 0 ? 1 : (double)done / total), allowTemporary: true), operation.Token);
                    }
                    operation.Token.ThrowIfCancellationRequested();
                    switch (Kind)
                    {
                        case PreviewKind.Picture:
                            var image = await Images.Decode(path, 0, true);
                            operation.Token.ThrowIfCancellationRequested();
                            if (body.Content is PreviewPicture picture) picture.Source = image;
                            else body.Content = new PreviewPicture(image, () =>
                            {
                                if (thumbnail && loading == null && !fullPicture) Load(true);
                            }, () => Expand(true));
                            break;
                        case PreviewKind.Media:
                            player = new PreviewPlayer(path, () => ShowStatus("This PC cannot play this file"), () => Expand(true), chosen.Poster?.Invoke());
                            body.Content = player;
                            break;
                        case PreviewKind.Pdf:
                            var pages = await Task.Run(() => PreviewFile.ReadPdf(path, operation.Token), operation.Token);
                            operation.Token.ThrowIfCancellationRequested();
                            var stack = new StackPanel();
                            foreach (var page in pages) stack.Children.Add(new Image { Source = page, StretchDirection = StretchDirection.DownOnly, Margin = new Thickness(0, 0, 0, 8) });
                            body.Content = new ScrollViewer { Content = stack, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
                            break;
                        default:
                            var text = await Task.Run(() => PreviewFile.BreakLongLines(PreviewFile.ReadText(path, chosen.Kind == PreviewKind.Text)), operation.Token);
                            operation.Token.ThrowIfCancellationRequested();
                            if (text == null)
                            {
                                ShowOther(chosen);
                                return;
                            }
                            Kind = PreviewKind.Text;
                            var view = new TextBox
                            {
                                Text = text, IsReadOnly = true, FontFamily = new FontFamily("Consolas"), TextWrapping = TextWrapping.Wrap, BorderThickness = new Thickness(0), Padding = new Thickness(10),
                                VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
                            };
                            view.SetResourceReference(Control.BackgroundProperty, "SurfaceRaised");
                            view.SetResourceReference(Control.ForegroundProperty, "Text");
                            view.SetResourceReference(System.Windows.Controls.Primitives.TextBoxBase.SelectionBrushProperty, "Accent");
                            body.Content = view;
                            break;
                    }
                    if (DiskCache.IsTemporaryPreview(path)) temporary = path;
                    ShowStatus(null);
                }
                catch (Exception error) when (operation.IsCancellationRequested || error is OperationCanceledException)
                {
                    return;
                }
                catch (PreviewSizeChanged changed)
                {
                    Confirm(changed.Size);
                }
                catch (Exception error) when (Images.Unreadable(error) || error is System.Security.Authentication.AuthenticationException || error is System.Net.Sockets.SocketException)
                {
                    if (thumbnail && (!(error is TransferRefused refusal) || refusal.Reason == "gone"))
                    {
                        Load(true);
                        return;
                    }
                    Log.Write("preview: " + Log.Describe(error));
                    ShowStatus(Kind == PreviewKind.Media && path != null ? "This PC cannot play this file"
                        : path == null ? error.Message : "This PC cannot preview this file", allowRetry: path == null);
                }
                finally
                {
                    if (path != temporary) DiskCache.DeleteTemporaryPreview(path);
                    if (loading == operation) loading = null;
                }
            }
        }

        void ShowOther(PreviewFile chosen)
        {
            Kind = PreviewKind.Other;
            VerticalAlignment = VerticalAlignment.Top;
            var details = new StackPanel { Orientation = Orientation.Horizontal };
            var icon = new System.Windows.Shapes.Path { Margin = new Thickness(0, 0, 12, 0) };
            icon.SetResourceReference(StyleProperty, "Icon");
            icon.SetResourceReference(System.Windows.Shapes.Path.DataProperty, "Icon.File");
            var facts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var size = new TextBlock { Text = FileTransfer.FormatSize(chosen.Size) };
            size.SetResourceReference(StyleProperty, "Body");
            facts.Children.Add(size);
            if (chosen.Modified is DateTime date)
            {
                var modified = new TextBlock { Text = date.ToString("d MMM yyyy HH:mm") };
                modified.SetResourceReference(StyleProperty, "Muted");
                facts.Children.Add(modified);
            }
            details.Children.Add(icon);
            details.Children.Add(facts);
            body.Content = details;
            ShowStatus(null);
        }
    }
}
