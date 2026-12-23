using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Duet
{
    sealed class Inbox
    {
        public static readonly Inbox Send = new Inbox("send");
        public static readonly Inbox Invite = new Inbox("invite");

        readonly string name;

        Inbox(string name) => this.name = name;

        public string SignalName => "Duet." + name;

        string Folder => Path.Combine(Log.DataDir, name);

        public void Queue(IEnumerable<string> lines)
        {
            Directory.CreateDirectory(Folder);
            var name = Path.Combine(Folder, Guid.NewGuid().ToString("N"));
            File.WriteAllLines(name + ".tmp", lines, Encoding.UTF8);
            File.Move(name + ".tmp", name + ".send");
        }

        public string[] Take()
        {
            if (!Directory.Exists(Folder)) return new string[0];
            var taken = new List<string>();
            foreach (var file in Directory.GetFiles(Folder, "*.send"))
            {
                taken.AddRange(File.ReadAllLines(file, Encoding.UTF8));
                File.Delete(file);
            }
            return taken.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        }
    }
}
