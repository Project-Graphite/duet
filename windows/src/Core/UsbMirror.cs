namespace Duet
{
    interface IUsbMirror
    {
        bool Available { get; }
        bool Chosen { get; }
        bool Running { get; }
        bool Starting { get; }
        string Status { get; }
        event System.Action Changed;
        void Start();
        void Stop();
    }
}
