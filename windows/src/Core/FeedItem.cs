using System;
using System.Threading.Tasks;
using System.Windows.Media;

namespace Duet
{
    sealed class FeedItem
    {
        public string Key;
        public DateTime Time;
        public bool Now;
        public bool Alert;
        public int Unread;
        public string Title;
        public string Kind;
        public string Text;
        public string Glyph;
        public ImageSource Picture;
        public FeatureAction[] Actions = new FeatureAction[0];
        public Func<string, Task<string>> Reply;
        public Action Open;
        public Action Dismiss;
    }
}
