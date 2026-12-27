using System;
using System.Net.Sockets;
using System.Runtime.InteropServices;

namespace Duet
{
    static class SocketExtensions
    {
        [DllImport("kernel32.dll")]
        static extern bool SetHandleInformation(IntPtr handle, uint mask, uint flags);

        public static Socket KeepFromPrograms(this Socket socket)
        {
            SetHandleInformation(socket.Handle, 1, 0);
            return socket;
        }
    }
}
