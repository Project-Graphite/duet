using System;
using System.Runtime.InteropServices;

namespace Duet
{
    static class NativeMedia
    {
        const string Library = "DuetMedia.dll";

        public const int CameraOpened = 1;
        public const int CameraKeyFrameNeeded = 3;

        public const uint VideoShowInactive = 1;
        public const uint VideoHidden = 2;
        public const uint AudioMuted = 1;
        public const uint AudioCaptureMuteLocal = 4;
        public const uint AudioCaptureSynthetic = 2;

        public const int VideoPointerDown = 1;
        public const int VideoPointerUp = 2;
        public const int VideoPointerMove = 3;
        public const int VideoWheel = 4;
        public const int VideoKeyDown = 5;
        public const int VideoCharacter = 7;
        public const int VideoClose = 8;
        public const int VideoKeyFrameNeeded = 9;
        public const int VideoHorizontalWheel = 10;
        public const int VideoPointerCancel = 11;
        public const int VideoSnapshotRequested = 12;
        public const int VideoRecordRequested = 13;
        public const int VideoRecordingEnded = 14;

        public const int PointerLeft = 0;
        public const int PointerRight = 1;
        public const int PointerMiddle = 2;

        public const uint ModifierControl = 2;
        public const uint ModifierAlt = 4;

        public const string UnusableMessage = "Duet's media component is missing or out of date. Reinstall Duet.";

        public const int NotSupported = unchecked((int)0x80070032);
        public const int ClassNotRegistered = unchecked((int)0x80040154);
        public const int AccessDenied = unchecked((int)0x80070005);

        public static bool Headless { get; set; }

        static readonly Lazy<bool> usable = new Lazy<bool>(() =>
        {
            try
            {
                Marshal.PrelinkAll(typeof(NativeMedia));
                return true;
            }
            catch (Exception error) when (error is DllNotFoundException || error is EntryPointNotFoundException || error is BadImageFormatException)
            {
                Log.Write("media component unusable: " + Log.Describe(error));
                return false;
            }
        });

        public static bool Usable => usable.Value;

        [StructLayout(LayoutKind.Sequential)]
        public struct VideoEvent
        {
            public int Kind;
            public int Code;
            public float X;
            public float Y;
            public uint Modifiers;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct Latency
        {
            public double LastMilliseconds;
            public double AverageMilliseconds;
            public double MaximumMilliseconds;
            public ulong Count;
            public ulong Dropped;
            public ulong Padded;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct DesktopMonitor
        {
            public IntPtr Handle;
            public int Left, Top, Right, Bottom;
            public int Primary, Refresh, Rotation;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string Device;
        }

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        public delegate void DesktopMonitorCallback([In] ref DesktopMonitor monitor);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        public delegate int DesktopPacketCallback(byte flags, long pts, IntPtr data, int size);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        public delegate void DesktopEndedCallback(int reason, int result);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern int DuetDesktopMonitors(DesktopMonitorCallback callback);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern int DuetDesktopStatus([In] ref DesktopMonitor monitor);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern int DuetDesktopStart([In] DesktopMonitor[] monitors, int count, int width, int height, int fps, int bitrate,
            uint flags, DesktopPacketCallback packet, DesktopEndedCallback ended, out IntPtr capture);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern void DuetDesktopKeyFrame(IntPtr capture);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern void DuetDesktopLocalCursor(IntPtr capture, int local);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern void DuetDesktopStop(IntPtr capture);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        public delegate void CameraCallback(IntPtr context, int kind, uint client, uint width, uint height, uint fps);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        public delegate void VideoCallback(IntPtr context, ref VideoEvent videoEvent);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Unicode, ExactSpelling = true)]
        public static extern int DuetCameraStart(string friendlyName, CameraCallback callback, IntPtr context, out IntPtr camera);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern int DuetCameraPush(IntPtr camera, byte flags, long ptsMicroseconds, byte[] data, uint size);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern int DuetCameraStop(IntPtr camera);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Unicode, ExactSpelling = true)]
        public static extern int DuetVideoCreate(string title, int width, int height, uint flags, VideoCallback callback, IntPtr context, out IntPtr video);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern int DuetVideoPush(IntPtr video, byte flags, long ptsMicroseconds, byte[] data, uint size);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Unicode, ExactSpelling = true)]
        public static extern int DuetVideoSetTitle(IntPtr video, string title);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern int DuetVideoSnapshot(IntPtr video, out uint width, out uint height, out IntPtr pixels);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Unicode, ExactSpelling = true)]
        public static extern int DuetVideoRecord(IntPtr video, string path);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern IntPtr DuetVideoGetWindow(IntPtr video);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern int DuetVideoGetLatency(IntPtr video, out Latency latency);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern void DuetVideoDestroy(IntPtr video);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern int DuetAudioOpen(uint flags, out IntPtr audio);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern int DuetAudioPush(IntPtr audio, byte[] data, uint size);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern int DuetAudioSetProcessVolume(uint pid, float volume);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern int DuetAudioGetLatency(IntPtr audio, out Latency latency);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern void DuetAudioClose(IntPtr audio);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        public delegate int AudioPacketCallback(byte flags, long pts, IntPtr data, int size);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        public delegate void AudioEndedCallback(int reason, int result);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern int DuetAudioCaptureStart(uint flags, int bitrate, AudioPacketCallback packet, AudioEndedCallback ended, out IntPtr capture);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern void DuetAudioCaptureStop(IntPtr capture);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern int DuetAacEncoderOpen(int sampleRate, int channels, int bitrate, out IntPtr encoder);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern int DuetAacEncoderEncode(IntPtr encoder, byte[] pcm, int size, long ptsMicroseconds, AudioPacketCallback packet);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern void DuetAacEncoderClose(IntPtr encoder);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern int DuetAacDecoderOpen(int sampleRate, int channels, byte[] config, int configSize, out IntPtr decoder);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern int DuetAacDecoderDecode(IntPtr decoder, byte[] data, int size, long ptsMicroseconds, AudioPacketCallback pcm);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern void DuetAacDecoderClose(IntPtr decoder);
    }
}
