using System.Runtime.InteropServices;

namespace Duet
{
    sealed class LockFeature : Feature
    {
        [DllImport("user32.dll", SetLastError = true)]
        static extern bool LockWorkStation();

        public LockFeature(PhoneLink link) : base(link)
        {
            link.On("lockPc", message =>
            {
                if (NativeMedia.Headless) Log.Write("lock PC asked by the phone (not locking under the test harness)");
                else if (!LockWorkStation()) Log.Write("lock PC failed: " + Marshal.GetLastWin32Error());
                else Log.Write("lock PC asked by the phone");
            });
        }
    }
}