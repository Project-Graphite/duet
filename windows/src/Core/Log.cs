using System;
using System.ComponentModel;
using System.IO;
using System.Net.Sockets;
using System.Text;

namespace Duet
{
    static class Log
    {
        public static string DataDir { get; set; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Duet");
        public static string LogsDir => Path.Combine(DataDir, "logs");
        static string FilePath => Path.Combine(LogsDir, "duet.log");
        static readonly object Gate = new object();

        public static string Masked(string serial) => serial.Length <= 4 ? serial : "…" + serial.Substring(serial.Length - 4);

        public static string Describe(Exception error)
        {
            var root = error.GetBaseException();
            return root.GetType().Name + (root is Win32Exception win32 ? " error " + win32.NativeErrorCode : " 0x" + root.HResult.ToString("X8")) + (root is SocketException socket ? " " + socket.SocketErrorCode : "");
        }

        public static void Write(string line)
        {
            lock (Gate)
            {
                Directory.CreateDirectory(LogsDir);
                var file = new FileInfo(FilePath);
                if (file.Exists && file.Length > 1024 * 1024) File.Copy(FilePath, FilePath + ".old", true);
                var append = file.Exists && file.Length <= 1024 * 1024;
                using (var writer = new StreamWriter(FilePath, append, Encoding.UTF8))
                    writer.WriteLine(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + "  " + line);
            }
        }
    }
}
