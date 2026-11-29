using System;

namespace Duet
{
    sealed class SharedSetting
    {
        readonly PhoneLink link;
        readonly Func<object, bool> accepts;
        readonly Func<object> read;
        readonly Action<object> write;
        readonly bool readOnly;
        object reported;

        public SharedSetting(PhoneLink link, string id, Func<object, bool> accepts, Func<object> read, Action<object> write, bool readOnly)
        {
            this.link = link;
            this.accepts = accepts;
            this.read = read;
            this.write = write;
            this.readOnly = readOnly;
            Id = id;
        }

        public string Id { get; }

        public bool OnPhone => read == null;

        public object Value => OnPhone ? reported : read();

        public bool Valid => accepts(Value);

        public bool Changeable => !readOnly && (!OnPhone || (link.IsConnected && reported != null));

        public bool Set(object value)
        {
            if (readOnly || !accepts(value) || Equals(value, Value)) return false;
            if (OnPhone) link.Send(Json.Message("setSetting", "id", Id, "value", value));
            else
            {
                write(value);
                link.SettingChanged();
            }
            return true;
        }

        public void Report(object value)
        {
            if (accepts(value)) reported = value;
        }

        public void ClearReport() => reported = null;
    }
}
