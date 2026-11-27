using System;
using System.Collections.Generic;
using System.Linq;

namespace Duet
{
    sealed class FeatureAction
    {
        public readonly string Label;
        public readonly Action Run;

        public FeatureAction(string label, Action run)
        {
            Label = label;
            Run = run;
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
        public event Action<string, string, string> Toast;

        public virtual bool HoldsRoute => false;

        public virtual string Title => null;

        public virtual string Status => null;

        public virtual bool Active => false;

        public virtual IEnumerable<FeatureAction> TrayItems() => Enumerable.Empty<FeatureAction>();

        public virtual FeatureAction MainAction => TrayItems().FirstOrDefault();

        public virtual System.Windows.FrameworkElement CreateView() => null;

        public virtual System.Windows.FrameworkElement CreateExtension() => null;

        public virtual System.Windows.FrameworkElement CreateSettingsSection() => null;

        public virtual System.Windows.FrameworkElement CreateAboutSection() => null;

        public virtual string Notice => null;

        public virtual bool TakeFiles(string[] paths) => false;

        public virtual void Shutdown()
        {
        }

        protected void Notify() => Changed?.Invoke();

        protected void ShowToast(string title, string text, string path = null) => Toast?.Invoke(title, text, path);
    }
}
