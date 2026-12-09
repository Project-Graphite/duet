using System;
using System.IO;
using System.Reflection;

namespace Duet
{
    static class StartupShortcut
    {
        static readonly string ShortcutPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup), "Duet.lnk");

        public static bool Exists => File.Exists(ShortcutPath);

        public static void Create() => ShortcutFile.Save(ShortcutPath, "--background", "Duet, your phone on this PC");

        public static void Remove()
        {
            if (File.Exists(ShortcutPath)) File.Delete(ShortcutPath);
        }
    }

    static class SendToShortcut
    {
        static readonly string ShortcutPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.SendTo), "Duet phone.lnk");

        public static void Create() => ShortcutFile.Save(ShortcutPath, "--send", "Send the selected files to your phone with Duet");
    }

    static class ShortcutFile
    {
        public static void Save(string path, string arguments, string description)
        {
            var shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
            var link = shell.GetType().InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { path });
            var type = link.GetType();
            type.InvokeMember("TargetPath", BindingFlags.SetProperty, null, link, new object[] { AppInfo.ExePath });
            type.InvokeMember("Arguments", BindingFlags.SetProperty, null, link, new object[] { arguments });
            type.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, link, new object[] { Path.GetDirectoryName(AppInfo.ExePath) });
            type.InvokeMember("Description", BindingFlags.SetProperty, null, link, new object[] { description });
            type.InvokeMember("Save", BindingFlags.InvokeMethod, null, link, null);
        }
    }
}
