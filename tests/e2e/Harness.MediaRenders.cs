using System.Reflection;
using System.Threading.Tasks;

namespace Duet.E2E
{
    sealed partial class Harness
    {
        void ForceCamera(CameraState state, string facing = null)
        {
            var camera = Of<CameraFeature>();
            const BindingFlags Hidden = BindingFlags.NonPublic | BindingFlags.Instance;
            typeof(CameraFeature).GetField("width", Hidden).SetValue(camera, 1920u);
            typeof(CameraFeature).GetField("height", Hidden).SetValue(camera, 1080u);
            typeof(CameraFeature).GetField("fps", Hidden).SetValue(camera, 30u);
            typeof(CameraFeature).GetProperty("FacingInUse").SetValue(camera, facing);
            typeof(CameraFeature).GetMethod("Set", Hidden).Invoke(camera, new object[] { state, null });
        }

        async Task RenderStates(string state, params string[] pages)
        {
            layoutFailures.Clear();
            var window = new MainWindow(link, features);
            try
            {
                foreach (var size in new[] { 100, 150 })
                {
                    Design.UseInterfaceSize(size);
                    foreach (var page in pages)
                    {
                        Navigate(window, page);
                        await Task.Delay(300);
                        foreach (var width in new double[] { 760, 1280, 2560 }) Snapshot(window, state + "-" + page.ToLowerInvariant() + "-" + width + (size == 150 ? "-150" : ""), width, width >= 2560 ? 1440 : 800);
                        CheckLayout(window, state + " " + page + " at " + size + "%", "dark");
                    }
                }
            }
            finally
            {
                Design.UseInterfaceSize(100);
                window.Close();
            }
            ReportLayout();
        }
    }
}
