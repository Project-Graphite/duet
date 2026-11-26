using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Duet.E2E
{
    sealed partial class Harness
    {
        static Dictionary<string, object> CameraParameters(int width = 1280, int height = 720) => new Dictionary<string, object> { ["facing"] = "back", ["width"] = width, ["height"] = height, ["fps"] = 30, ["bitrate"] = width * height >= 1920 * 1080 ? 8000000 : 4000000 };

        static byte[] Line(Dictionary<string, object> message) => Encoding.UTF8.GetBytes(Json.Write(message) + "\n");

        static byte[] ReadyLineFor(int width, int height) => Line(Json.Message("streamReady", "codec", "h264", "width", width, "height", height, "fps", 30, "facing", "back", "facings", new[] { "back", "front" }));

        static readonly byte[] ReadyLine = ReadyLineFor(1280, 720);

        async Task<FakeSession> AcceptFakeStream(int width = 1280, int height = 720)
        {
            var phoneSide = await fake.AcceptAsync(10);
            var first = await phoneSide.ReadAsync(10);
            Expect(first.Str("t") == "camera" && first.Str("pcId") == link.PcId && first.Str("token") == fake.Token, "a camera first line with pcId and token, got " + Json.Write(first));
            Expect(first.Str("facing") == "back" && first.Int("width") == width && first.Int("height") == height && first.Int("fps") == 30 && first.Int("bitrate") == (int)CameraParameters(width, height)["bitrate"], "the camera parameters in the first line, got " + Json.Write(first));
            return phoneSide;
        }

        async Task FakeStream()
        {
            var config = new byte[] { 0, 0, 0, 1, 0x67, 0x0A, 0x0A, 0, 0, 0, 1, 0x68, 0x0A };
            var key = new byte[] { 0, 0, 0, 1, 0x65, 0x0A, 0x88, 0x0A };
            var plain = new byte[] { 0, 0, 0, 1, 0x41, 0x0A };

            var recorder = new StreamRecorder(dispatcher);
            var channel = link.OpenStream("camera", CameraParameters(), recorder);
            using (var phoneSide = await AcceptFakeStream())
            {
                phoneSide.Write(Json.Message("streamPending", "reason", "permission"));
                phoneSide.Write(Json.Message("streamPending", "reason", "tap"));
                await Until("both pending reasons", () => recorder.PendingReasons.SequenceEqual(new[] { "permission", "tap" }), 5);
                Expect(recorder.ReadyParameters == null, "no ready while pending");
                phoneSide.WriteBytes(ReadyLine.Concat(StreamRecorder.Encode(PacketFlags.Config, 0, config)).ToArray());
                phoneSide.WriteBytes(StreamRecorder.Encode(PacketFlags.KeyFrame, 33333, key).Concat(StreamRecorder.Encode(PacketFlags.None, 66666, plain)).Concat(StreamRecorder.Encode(PacketFlags.None, long.MaxValue, new byte[0])).ToArray());
                await Until("four packets", () => recorder.Packets.Length == 4, 5);
                var packets = recorder.Packets;
                Expect(recorder.ReadyParameters.Str("codec") == "h264" && recorder.ReadyParameters.Int("width") == 1280, "the ready parameters");
                Expect(packets[0].Flags == PacketFlags.Config && packets[0].Pts == 0 && packets[0].Payload.SequenceEqual(config), "the config packet read right after the ready line");
                Expect(packets[1].Flags == PacketFlags.KeyFrame && packets[1].Pts == 33333 && packets[1].Payload.SequenceEqual(key), "the key frame packet");
                Expect(packets[2].Flags == PacketFlags.None && packets[2].Pts == 66666 && packets[2].Payload.SequenceEqual(plain), "the plain packet");
                Expect(packets[3].Pts == long.MaxValue && packets[3].Payload.Length == 0, "an empty packet with the largest pts");
                channel.Send(Json.Message("keyframe"));
                Expect((await phoneSide.ReadAsync(5)).Str("t") == "keyframe", "the keyframe request to reach the phone");
                phoneSide.WriteBytes(StreamRecorder.Encode(PacketFlags.End, 99999, Encoding.UTF8.GetBytes("stopped-on-phone")));
                await Until("the end reason", () => recorder.EndReason != null, 5);
                Expect(recorder.EndReason == "stopped-on-phone", "the phone's end reason, got " + recorder.EndReason);
                Expect(recorder.Packets.Length == 4, "the end packet not to be delivered as a packet");
                Expect(!recorder.CalledOnUi, "no stream callback on the UI thread");
            }

            await FakeStreamEnds("rejected busy", "busy", phoneSide => phoneSide.Write(Json.Message("rejected", "reason", "busy")));
            await FakeStreamEnds("closed before ready, as for a bad token", "connection-lost", phoneSide => phoneSide.Dispose());
            await FakeStreamEnds("an unknown, very long rejection", "unavailable", phoneSide => phoneSide.Write(Json.Message("rejected", "reason", new string('x', 100000))));
            await FakeStreamEnds("an unknown end reason", "stopped-on-phone", phoneSide => phoneSide.WriteBytes(ReadyLine.Concat(StreamRecorder.Encode(PacketFlags.End, 0, Encoding.UTF8.GetBytes(new string('y', 100000)))).ToArray()));
            await FakeStreamEnds("a broken line before ready", "protocol-error", phoneSide => phoneSide.WriteRaw("{\"t\":\n"));
            await FakeStreamEnds("a packet over 4 MiB after one of exactly 4 MiB", "protocol-error", phoneSide =>
                phoneSide.WriteBytes(ReadyLine.Concat(StreamRecorder.Encode(PacketFlags.None, 1, new byte[StreamChannel.MaxPacket])).Concat(StreamRecorder.Encode(PacketFlags.None, 2, new byte[0]).Take(9)).Concat(new byte[] { 0, 0x40, 0, 1 }).ToArray()), 1);
            await FakeStreamEnds("a truncated packet", "connection-lost", phoneSide =>
            {
                phoneSide.WriteBytes(ReadyLine.Concat(StreamRecorder.Encode(PacketFlags.None, 1, new byte[100]).Take(13 + 10)).ToArray());
                phoneSide.Dispose();
            });
            await FakeStreamEnds("a close after the last whole packet, without an end packet", "connection-lost", phoneSide =>
            {
                phoneSide.WriteBytes(ReadyLine.Concat(StreamRecorder.Encode(PacketFlags.KeyFrame, 1, new byte[] { 0, 0, 0, 1, 0x65 })).ToArray());
                phoneSide.Dispose();
            }, 1);

            var closing = new StreamRecorder(dispatcher);
            var closingChannel = link.OpenStream("camera", CameraParameters(), closing);
            using (var phoneSide = await AcceptFakeStream())
            {
                phoneSide.WriteBytes(ReadyLine);
                await Until("ready", () => closing.ReadyParameters != null, 5);
                closingChannel.Close("stopped-on-pc");
                await Until("the local close to end the stream", () => closing.EndReason != null && phoneSide.EndReason != null, 5);
                Expect(closing.EndReason == "stopped-on-pc", "the local reason, got " + closing.EndReason);
            }

            var sessionEnd = new StreamRecorder(dispatcher);
            link.OpenStream("camera", CameraParameters(), sessionEnd);
            using (var phoneSide = await AcceptFakeStream())
            {
                phoneSide.WriteBytes(ReadyLine);
                await Until("ready", () => sessionEnd.ReadyParameters != null, 5);
                fakeSession.Dispose();
                await Until("the session's end to close the stream", () => sessionEnd.EndReason != null && phoneSide.EndReason != null, 20);
                Expect(sessionEnd.EndReason == "session-ended", "session-ended, got " + sessionEnd.EndReason);
            }
            var offline = new StreamRecorder(dispatcher);
            link.OpenStream("camera", CameraParameters(), offline);
            await Until("a stream opened without a session to end", () => offline.EndReason != null, 5);
            Expect(offline.EndReason == "not-connected", "not-connected, got " + offline.EndReason);
            await AcceptFakeReconnect();
        }

        async Task FakeStreamEnds(string what, string reason, Action<FakeSession> phoneDoes, int packets = 0)
        {
            var recorder = new StreamRecorder(dispatcher);
            link.OpenStream("camera", CameraParameters(), recorder);
            using (var phoneSide = await AcceptFakeStream())
            {
                phoneDoes(phoneSide);
                await Until(what + " to end the stream", () => recorder.EndReason != null, 10);
                Expect(recorder.EndReason == reason && recorder.Packets.Length == packets, what + " to end with " + reason + " after " + packets + " packets, got " + recorder.EndReason + " after " + recorder.Packets.Length);
                await Until(what + " to close the connection", () => phoneSide.EndReason != null, 5);
            }
        }
    }
}
