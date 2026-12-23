using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace Duet
{
    partial class Settings
    {
        public int[] WindowPlacement;
    }

    sealed partial class MainWindow
    {
        [StructLayout(LayoutKind.Sequential)]
        internal struct Placement
        {
            public int Length;
            public int Flags;
            public int ShowCommand;
            public int MinX;
            public int MinY;
            public int MaxX;
            public int MaxY;
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        internal const int ShowNormal = 1;
        internal const int ShowMaximized = 3;
        internal const int RestoreToMaximized = 2;

        [DllImport("user32.dll")]
        static extern bool GetWindowPlacement(IntPtr window, ref Placement placement);

        [DllImport("user32.dll")]
        static extern bool SetWindowPlacement(IntPtr window, ref Placement placement);

        void LimitSize() => LimitSize(VisualTreeHelper.GetDpi(this));

        void LimitSize(DpiScale dpi)
        {
            var handle = new WindowInteropHelper(this).Handle;
            var width = SystemParameters.WorkArea.Width;
            var height = SystemParameters.WorkArea.Height;
            if (handle != IntPtr.Zero)
            {
                var working = System.Windows.Forms.Screen.FromHandle(handle).WorkingArea;
                width = working.Width / dpi.DpiScaleX;
                height = working.Height / dpi.DpiScaleY;
            }
            MinWidth = Math.Min(560 * Design.Zoom.ScaleX, width);
            MinHeight = Math.Min(480 * Design.Zoom.ScaleX, height);
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            if (!(link.Settings.WindowPlacement is int[] saved) || saved.Length != 5) return;
            var placement = new Placement { Length = Marshal.SizeOf(typeof(Placement)), ShowCommand = saved[4] == 1 ? ShowMaximized : ShowNormal, MinX = -1, MinY = -1, MaxX = -1, MaxY = -1, Left = saved[0], Top = saved[1], Right = saved[2], Bottom = saved[3] };
            SetWindowPlacement(new WindowInteropHelper(this).Handle, ref placement);
        }

        internal Placement CurrentPlacement()
        {
            var placement = new Placement { Length = Marshal.SizeOf(typeof(Placement)) };
            GetWindowPlacement(new WindowInteropHelper(this).Handle, ref placement);
            return placement;
        }

        internal void SavePlacement(Placement placement)
        {
            link.Settings.WindowPlacement = new[] { placement.Left, placement.Top, placement.Right, placement.Bottom, placement.ShowCommand == ShowMaximized || (placement.Flags & RestoreToMaximized) != 0 ? 1 : 0 };
            link.Settings.Save();
        }
    }
}
