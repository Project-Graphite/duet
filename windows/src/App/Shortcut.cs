using System;
using System.IO;
using System.Reflection;

namespace Duet
{
    static class StartupShortcut
    {
        static readonly string ShortcutPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup), "Duet.lnk");

        public static bool Exists => File.Exists(ShortcutPath);

        public static void Create()
        {
            var shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
            var link = shell.GetType().InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { ShortcutPath });
            var type = link.GetType();
            type.InvokeMember("TargetPath", BindingFlags.SetProperty, null, link, new object[] { AppInfo.ExePath });
            type.InvokeMember("Arguments", BindingFlags.SetProperty, null, link, new object[] { "--background" });
            type.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, link, new object[] { Path.GetDirectoryName(AppInfo.ExePath) });
            type.InvokeMember("Description", BindingFlags.SetProperty, null, link, new object[] { "Duet, your phone on this PC" });
            type.InvokeMember("Save", BindingFlags.InvokeMethod, null, link, null);
        }

        public static void Remove()
        {
            if (File.Exists(ShortcutPath)) File.Delete(ShortcutPath);
        }
    }
}
