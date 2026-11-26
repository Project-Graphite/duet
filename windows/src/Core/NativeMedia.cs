using System;
using System.Runtime.InteropServices;

namespace Duet
{
    static class NativeMedia
    {
        const string Library = "DuetMedia.dll";

        public const int CameraOpened = 1;
        public const int CameraClosed = 2;
        public const int CameraKeyFrameNeeded = 3;

        public const int NotSupported = unchecked((int)0x80070032);
        public const int ClassNotRegistered = unchecked((int)0x80040154);
        public const int AccessDenied = unchecked((int)0x80070005);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        public delegate void CameraCallback(IntPtr context, int kind, uint client, uint width, uint height);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Unicode, ExactSpelling = true)]
        public static extern int DuetCameraStart(string friendlyName, CameraCallback callback, IntPtr context, out IntPtr camera);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern int DuetCameraPush(IntPtr camera, byte flags, long ptsMicroseconds, byte[] data, uint size);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern int DuetCameraStop(IntPtr camera);
    }
}
