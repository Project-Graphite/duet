using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Threading;
using System.Threading.Tasks;

namespace Duet
{
    sealed partial class PhoneLink
    {
        static readonly TimeSpan HoldFor = TimeSpan.FromSeconds(30);
        static readonly TimeSpan ShowSwitchingAfter = TimeSpan.FromSeconds(2);

        readonly List<OutgoingVideoStream> outgoing = new List<OutgoingVideoStream>();
        volatile Delivery delivery;
        object hold;
        Route heldRoute;
        bool saver;

        public bool Switching { get; private set; }

        public StreamLimits Limits => LimitsOver(Route);
        public bool SavingData => Limits == StreamLimits.Saving;

        public event Action LimitsChanged;

        bool Held => hold != null;
        bool Seeking => State == LinkState.Searching || Held;
        object Conversation => delivery ?? (object)session;

        StreamLimits LimitsOver(Route route) => route?.Kind != RouteKind.Away ? StreamLimits.Local : saver ? StreamLimits.Saving : StreamLimits.Away;

        void Save(bool on)
        {
            if (saver == on) return;
            saver = session.Saving = on;
            foreach (var stream in streams) stream.Adjust();
            LimitsChanged?.Invoke();
            Notify();
        }

        void Hold(PhoneSession dropped, string reason)
        {
            Log.Write("session held for another route: " + reason);
            var started = hold = new object();
            heldRoute = dropped.Route;
            session = null;
            delivery.Suspend();
            CloseAwayPipes(dropped);
            searchingSince = DateTime.UtcNow;
            lastDirectAttempt = DateTime.MinValue;
            ResetBackoff();
            if (AllowsWiFi) discovery.ProbeNow();
            TryDirectReconnect();
            Task.Delay(ShowSwitchingAfter).ContinueWith(_ => OnUi(() =>
            {
                if (hold != started) return;
                Switching = true;
                Notify();
            }));
            Task.Delay(HoldFor).ContinueWith(_ => OnUi(() =>
            {
                if (hold == started) EndSession(null, "no other route in " + HoldFor.TotalSeconds + " s");
            }));
        }

        void ForgetHold()
        {
            hold = null;
            heldRoute = null;
            Switching = false;
        }

        Dictionary<string, object> Hello(PhoneSession opening, PairedPhone phone, bool resume)
        {
            var hello = Json.Message("hello", "v", 1, "pcId", trust.PcId, "pcName", Environment.MachineName, "token", phone.Token, "app", AppInfo.Version, "resume", resume, "handover", true);
            if (delivery?.Complete != true) return hello;
            opening.Told = delivery.Received;
            hello["session"] = delivery.Id;
            hello["received"] = opening.Told;
            return hello;
        }

        void Promote(PhoneSession next, Dictionary<string, object> welcome)
        {
            var previous = session;
            if (delivery != null && welcome.Bool("resumed") && welcome.Str("session") == delivery.Id)
            {
                session = next;
                nextSession = null;
                ForgetHold();
                next.Delivery = delivery;
                if (saver) next.Saving = true;
                delivery.Continue(next, welcome.Long("received"), next.Told);
                foreach (var stream in streams) stream.Move();
                outgoing.RemoveAll(stream => stream.IsClosed);
                foreach (var stream in outgoing) stream.Move();
                TlsChannel[] left;
                lock (running) left = running.Where(entry => entry.Value.Transfer && entry.Value.Source != next).Select(entry => entry.Key).ToArray();
                foreach (var channel in left) channel.Dispose();
            }
            else if (Held) EndSession(null, "the phone started a new session");
            else
            {
                PcScreenSessionEnded?.Invoke();
                session = next;
                nextSession = null;
                delivery = null;
                CloseStreams("session-ended");
            }
            if (previous != null)
            {
                CloseAwayPipes(previous);
                previous.Close("moved to " + next.Route.Kind);
            }
            UpdateProbing();
        }

        PhoneSession Carrying(object conversation, CancellationToken stop)
        {
            while (true)
            {
                if (stop.IsCancellationRequested || conversation == null || conversation != Conversation) throw new TransferRefused("disconnected") { Final = true };
                if (session is PhoneSession ready && !ready.IsClosed) return ready;
                Thread.Sleep(50);
            }
        }

        Func<CancellationToken, TlsChannel> StreamOpener(string kind)
        {
            var conversation = Conversation;
            var fingerprint = Phone?.Fingerprint;
            return stop =>
            {
                var source = Carrying(conversation, stop);
                if (source.Route.Kind == RouteKind.Bluetooth) throw new TransferRefused("needs-wifi") { Final = true };
                return ChannelOpener(source, fingerprint, kind, false)(stop);
            };
        }

        void MoveToWiFi(string address, int? port)
        {
            if (!AllowsWiFi || connecting || port == null || !CanMoveTo(RouteKind.WiFi) || !IPAddress.TryParse(address, out var host) || IsOwnAddress(host)) return;
            Connect(Route.WiFi(host, port.Value), true, false);
        }

        sealed class RunningChannel
        {
            public PhoneSession Source;
            public bool Transfer;
        }

        void EndStream(string id) => Send(Json.Message("streamEnd", "stream", id));
    }
}
