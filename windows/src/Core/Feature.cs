using System;
using System.Collections.Generic;
using System.Linq;

namespace Duet
{
    sealed class FeatureAction
    {
        public readonly string Label;
        public readonly Action Run;
        public readonly bool Enabled;

        public FeatureAction(string label, Action run, bool enabled = true)
        {
            Label = label;
            Run = run;
            Enabled = enabled;
        }
    }

    sealed class PageSection
    {
        public readonly string Title;
        public readonly Page Body;
        public readonly string Within;

        public PageSection(string title, Page body, string within = null)
        {
            Title = title;
            Body = body;
            Within = within;
        }
    }

    abstract class Feature
    {
        protected readonly PhoneLink Link;

        protected Feature(PhoneLink link)
        {
            Link = link;
            link.Add(this);
        }

        public event Action Changed;
        public event Action<PopupKind, string, string, string> Toast;
        public event Action<Toast> RichToast;
        public event Action OpenRequested;
        public event Action PhoneNeeded;

        public bool Included => Link.Includes(this);

        public virtual bool HoldsRoute => false;

        public virtual bool Offered => true;

        public virtual string Title => null;

        public virtual string Id => GetType().Name.Replace("Feature", "");

        public virtual string Glyph => "Dashboard";

        public virtual System.Windows.FrameworkElement CreateWidget() => null;

        public virtual string WidgetSize => "small";

        public virtual bool WidgetShown => Link.IsConnected;

        public virtual bool WidgetLoading => false;

        public virtual string WidgetTitle => Title;

        public virtual string WidgetEmpty => null;

        public virtual string Status => null;

        public virtual bool Active => false;

        public virtual int Unread => 0;

        public string ResultLine { get; private set; }

        public bool ResultFailed { get; private set; }

        public int Attention => Unread + (ResultFailed ? 1 : 0);

        public virtual IEnumerable<FeatureAction> TrayItems() => Enumerable.Empty<FeatureAction>();

        public virtual FeatureAction MainAction => TrayItems().FirstOrDefault();

        public virtual FeatureAction Quick => null;

        public virtual System.Windows.FrameworkElement CreateView() => null;

        public virtual string SectionTitle => Title;

        public virtual IEnumerable<PageSection> CreateSections()
        {
            if (CreateView() is Page view) yield return new PageSection(SectionTitle, view);
        }

        public virtual IEnumerable<FeatureAction> HeaderActions()
        {
            if (MainAction != null) yield return MainAction;
        }

        public virtual System.Windows.FrameworkElement CreateExtension() => null;

        public virtual System.Windows.FrameworkElement CreateSettingsSection() => null;

        public virtual System.Windows.FrameworkElement CreateAboutSection() => null;

        public virtual string Notice => null;

        public virtual IEnumerable<PaletteEntry> Search(string query) => Enumerable.Empty<PaletteEntry>();

        public virtual bool TakeFiles(string[] paths) => false;

        public virtual void Shutdown()
        {
        }

        public virtual void Resume()
        {
        }

        protected void Notify() => Changed?.Invoke();

        protected void ShowToast(PopupKind kind, string title, string text, string path = null)
        {
            if (Included) Toast?.Invoke(kind, title, text, path);
        }

        protected void AskForPhone(string title, string text)
        {
            ShowToast(PopupKind.Errors, title, text);
            PhoneNeeded?.Invoke();
        }

        protected void ShowToast(Toast toast)
        {
            if (Included) RichToast?.Invoke(toast);
        }

        protected void ReportError(string title, string text, PopupKind kind = PopupKind.Errors) => Report(kind, true, title, text, null);

        protected void ReportDone(string title, string text, string path = null) => Report(PopupKind.Errors, false, title, text, path);

        void Report(PopupKind kind, bool failed, string title, string text, string path)
        {
            ResultLine = title + (title.EndsWith("…") ? " " : ". ") + text;
            ResultFailed = failed;
            ShowToast(kind, title, text, path);
            Notify();
        }

        public void ClearResult()
        {
            if (ResultLine == null) return;
            ResultLine = null;
            ResultFailed = false;
            Notify();
        }

        public void RequestOpen() => OpenRequested?.Invoke();
    }
}
