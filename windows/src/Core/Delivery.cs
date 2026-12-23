using System.Collections.Generic;
using System.IO;

namespace Duet
{
    sealed class Delivery
    {
        const int KeptBytes = 4 * 1024 * 1024;
        static readonly HashSet<string> Uncounted = new HashSet<string> { "hello", "welcome", "rejected", "ping", "pong", "pace", "received", "moving", "awayPipe", "awayPipeRefused" };

        readonly Queue<byte[]> kept = new Queue<byte[]>();
        PhoneSession carrier;
        long confirmed;
        long repeated;
        int keptBytes;
        bool lost;

        public Delivery(string id, PhoneSession carrier)
        {
            Id = id;
            this.carrier = carrier;
        }

        public string Id { get; }

        public long Received { get; private set; }

        public bool Complete
        {
            get { lock (kept) return !lost; }
        }

        public static bool Counts(string type) => type != null && !Uncounted.Contains(type);

        public bool Send(Dictionary<string, object> message)
        {
            byte[] frame;
            try
            {
                frame = TlsChannel.Encode(message);
            }
            catch (InvalidDataException error)
            {
                Log.Write("session: refused to send, " + Log.Describe(error));
                return false;
            }
            lock (kept)
            {
                if (!Counts(message.Str("t"))) return carrier?.Send(frame) == true;
                kept.Enqueue(frame);
                keptBytes += frame.Length;
                while (keptBytes > KeptBytes)
                {
                    lost = true;
                    Drop();
                }
                carrier?.Send(frame);
                return true;
            }
        }

        public bool Accept()
        {
            if (repeated > 0)
            {
                repeated--;
                return false;
            }
            Received++;
            return true;
        }

        public void Confirm(long received)
        {
            lock (kept)
                while (confirmed < received && kept.Count > 0) Drop();
        }

        public void Suspend()
        {
            lock (kept) carrier = null;
        }

        public void Continue(PhoneSession next, long received, long told)
        {
            repeated = Received - told;
            lock (kept)
            {
                Confirm(received);
                carrier = next;
                foreach (var frame in kept) next.Send(frame);
            }
        }

        void Drop()
        {
            keptBytes -= kept.Dequeue().Length;
            confirmed++;
        }
    }
}
