using System;
using System.Collections.Generic;
using System.Linq;

namespace Duet
{
    sealed class TrayItem
    {
        public readonly string Label;
        public readonly Action Action;

        public TrayItem(string label, Action action)
        {
            Label = label;
            Action = action;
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

        public virtual IEnumerable<TrayItem> TrayItems() => Enumerable.Empty<TrayItem>();

        public virtual void Shutdown()
        {
        }

        protected void Notify() => Changed?.Invoke();

        protected void ShowToast(string title, string text, string path = null) => Toast?.Invoke(title, text, path);
    }
}
