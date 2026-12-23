namespace Duet
{
    sealed class Transfer
    {
        readonly bool incoming;
        readonly long size;

        public Transfer(string name, long size, bool incoming)
        {
            Name = name;
            this.size = size;
            this.incoming = incoming;
        }

        public string Name { get; }
        public string Path { get; private set; }
        public bool Moving { get; private set; } = true;
        public bool Failed { get; private set; }
        public double Progress { get; private set; }

        public string StateText => Failed ? incoming ? "not received" : "not sent"
            : Moving ? (int)(Progress * 100) + "%"
            : incoming ? "received" : "sent";

        public bool Moved(long bytes)
        {
            var before = (int)(Progress * 100);
            Progress = size == 0 ? 1 : (double)bytes / size;
            return (int)(Progress * 100) != before;
        }

        public void Finish(string path, bool failed)
        {
            Moving = false;
            Failed = failed;
            Path = path;
        }
    }
}
