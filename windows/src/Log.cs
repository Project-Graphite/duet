using System;
using System.IO;
using System.Text;

namespace Duet
{
    static class Log
    {
        public static readonly string DataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Duet");
        public static readonly string LogsDir = Path.Combine(DataDir, "logs");
        static readonly string FilePath = Path.Combine(LogsDir, "duet.log");
        static readonly object Gate = new object();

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
