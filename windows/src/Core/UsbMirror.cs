namespace Duet
{
    interface IUsbMirror
    {
        bool Available { get; }
        bool Chosen { get; }
        bool Running { get; }
        bool Starting { get; }
        string Status { get; }
        string RecordPath { get; set; }
        System.Action<string> RecordingFinished { get; set; }
        System.Action StartFailed { get; set; }
        event System.Action Changed;
        void Start();
        void Stop();
    }
}
