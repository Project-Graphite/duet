using System;
using System.Runtime.InteropServices;
using System.Text;

namespace Duet
{
    static class InputDesktop
    {
        [DllImport("user32.dll")]
        static extern IntPtr OpenInputDesktop(uint flags, bool inherit, uint access);

        [DllImport("user32.dll")]
        static extern bool CloseDesktop(IntPtr desktop);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern bool GetUserObjectInformation(IntPtr desktop, int index, StringBuilder name, int length, out int needed);

        public static bool Interactive()
        {
            var desktop = OpenInputDesktop(0, false, 1);
            if (desktop == IntPtr.Zero) return false;
            try
            {
                var name = new StringBuilder(64);
                return GetUserObjectInformation(desktop, 2, name, name.Capacity * sizeof(char), out _) &&
                    string.Equals(name.ToString(), "Default", StringComparison.OrdinalIgnoreCase);
            }
            finally { CloseDesktop(desktop); }
        }
    }
}
