using System;
using System.Runtime.InteropServices;
using System.Text;

namespace Duet
{
    sealed class MirrorDrop : IDisposable
    {
        const int WindowProcedureIndex = -4;
        const uint DropFilesMessage = 0x0233;

        delegate IntPtr WindowProcedure(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
        static extern IntPtr GetWindowLongPtr(IntPtr window, int index);

        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
        static extern IntPtr SetWindowLongPtr(IntPtr window, int index, IntPtr value);

        [DllImport("user32.dll", EntryPoint = "CallWindowProcW")]
        static extern IntPtr CallWindowProc(IntPtr previous, IntPtr window, uint message, IntPtr wParam, IntPtr lParam);

        [DllImport("shell32.dll")]
        static extern void DragAcceptFiles(IntPtr window, bool accept);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern uint DragQueryFile(IntPtr drop, uint index, StringBuilder file, uint capacity);

        [DllImport("shell32.dll")]
        static extern void DragFinish(IntPtr drop);

        readonly IntPtr window;
        readonly Action<string[]> dropped;
        readonly WindowProcedure procedure;
        readonly IntPtr replacement;
        readonly IntPtr previous;

        public MirrorDrop(IntPtr window, Action<string[]> dropped)
        {
            this.window = window;
            this.dropped = dropped;
            procedure = Handle;
            replacement = Marshal.GetFunctionPointerForDelegate(procedure);
            previous = GetWindowLongPtr(window, WindowProcedureIndex);
            SetWindowLongPtr(window, WindowProcedureIndex, replacement);
            DragAcceptFiles(window, true);
        }

        IntPtr Handle(IntPtr target, uint message, IntPtr wParam, IntPtr lParam)
        {
            if (message != DropFilesMessage) return CallWindowProc(previous, target, message, wParam, lParam);
            var paths = new string[DragQueryFile(wParam, 0xFFFFFFFF, null, 0)];
            for (uint index = 0; index < paths.Length; index++)
            {
                var path = new StringBuilder((int)DragQueryFile(wParam, index, null, 0) + 1);
                DragQueryFile(wParam, index, path, (uint)path.Capacity);
                paths[index] = path.ToString();
            }
            DragFinish(wParam);
            dropped(paths);
            return IntPtr.Zero;
        }

        public void Dispose()
        {
            DragAcceptFiles(window, false);
            if (GetWindowLongPtr(window, WindowProcedureIndex) == replacement) SetWindowLongPtr(window, WindowProcedureIndex, previous);
        }
    }
}
