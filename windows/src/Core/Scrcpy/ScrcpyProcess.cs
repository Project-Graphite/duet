using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace Duet
{
    sealed class ScrcpyOptions
    {
        public string VideoBitrate;
        public int MaxFps;
        public int MaxSize;
        public int AudioDelayMs;
        public bool TurnScreenOff;
        public bool AudioOnly;
        public string App;
        public string Title;
        public string RecordPath;
        public Action<string> RecordingFinished;
    }

    sealed class ScrcpyProcess
    {
        public const string Version = "5.0.1";
        static string ScrcpyPath => Path.Combine(Adb.EngineDir, "scrcpy.exe");

        static readonly IntPtr Job = CreateKillOnCloseJob();

        [StructLayout(LayoutKind.Sequential)]
        struct ExtendedLimits
        {
            public long PerProcessUserTimeLimit;
            public long PerJobUserTimeLimit;
            public int LimitFlags;
            public IntPtr MinimumWorkingSetSize;
            public IntPtr MaximumWorkingSetSize;
            public int ActiveProcessLimit;
            public IntPtr Affinity;
            public int PriorityClass;
            public int SchedulingClass;
            public ulong ReadOperationCount;
            public ulong WriteOperationCount;
            public ulong OtherOperationCount;
            public ulong ReadTransferCount;
            public ulong WriteTransferCount;
            public ulong OtherTransferCount;
            public IntPtr ProcessMemoryLimit;
            public IntPtr JobMemoryLimit;
            public IntPtr PeakProcessMemoryUsed;
            public IntPtr PeakJobMemoryUsed;
        }

        [DllImport("user32.dll")]
        static extern bool SetForegroundWindow(IntPtr window);

        [DllImport("user32.dll")]
        static extern bool ShowWindow(IntPtr window, int command);

        [DllImport("user32.dll")]
        static extern bool IsIconic(IntPtr window);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr CreateJobObject(IntPtr attributes, string name);

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool SetInformationJobObject(IntPtr job, int informationClass, ref ExtendedLimits limits, int size);

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);

        static IntPtr CreateKillOnCloseJob()
        {
            var job = CreateJobObject(IntPtr.Zero, null);
            var limits = new ExtendedLimits { LimitFlags = 0x2000 };
            if (job == IntPtr.Zero || !SetInformationJobObject(job, 9, ref limits, Marshal.SizeOf(typeof(ExtendedLimits)))) throw new Win32Exception();
            return job;
        }

        readonly Action<Action> onUi;
        Process engine;
        bool recording;

        public ScrcpyProcess(Action<Action> onUi)
        {
            this.onUi = onUi;
        }

        public bool Running => engine != null;
        public int? ProcessId => engine != null && !engine.HasExited ? engine.Id : (int?)null;

        public Task Stopped { get; private set; } = Task.FromResult(true);

        public void Launch(string serial, Settings settings, string phoneName, Action<bool, string> exited, string recordPath = null, Action<string> recordingFinished = null) =>
            Launch(serial, new ScrcpyOptions
            {
                VideoBitrate = settings.VideoBitrateMbps + "M",
                MaxFps = settings.FrameRateLimit,
                MaxSize = settings.MaxSize,
                AudioDelayMs = settings.AudioDelayMs,
                TurnScreenOff = settings.TurnScreenOff,
                RecordPath = recordPath,
                RecordingFinished = recordingFinished
            }, phoneName, exited);

        public void Launch(string serial, ScrcpyOptions options, string phoneName, Action<bool, string> exited)
        {
            var process = new Process
            {
                StartInfo = Adb.Pinned(new ProcessStartInfo(ScrcpyPath, Arguments(serial, options, phoneName))
                {
                    CreateNoWindow = true,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    WorkingDirectory = Adb.EngineDir
                }),
                EnableRaisingEvents = true
            };
            var lastError = "";
            var done = new TaskCompletionSource<bool>();
            process.OutputDataReceived += (s, e) => { if (e.Data != null) Log.Write("scrcpy: " + e.Data.Replace(serial, Log.Masked(serial))); };
            process.ErrorDataReceived += (s, e) => { if (e.Data == null) return; Log.Write("scrcpy: " + e.Data.Replace(serial, Log.Masked(serial))); if (e.Data.StartsWith("ERROR")) lastError = e.Data; };
            process.Exited += (s, e) =>
            {
                process.WaitForExit();
                done.TrySetResult(true);
                onUi(() =>
                {
                    var exitCode = process.ExitCode;
                    process.Dispose();
                    if (options.RecordPath != null) options.RecordingFinished?.Invoke(options.RecordPath);
                    if (engine != process) return;
                    engine = null;
                    exited(exitCode != 0, lastError.Length > 0 ? lastError : "scrcpy exited with code " + exitCode + ".");
                });
            };
            process.Start();
            recording = options.RecordPath != null;
            if (!AssignProcessToJobObject(Job, process.Handle)) Log.Write("scrcpy could not be tied to Duet's lifetime: " + Log.Describe(new Win32Exception()));
            Stopped = done.Task;
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
            engine = process;
        }

        static int appWindows;

        static string Quoted(string value) => "\"" + Regex.Replace(value.Replace("\"", "'"), @"(\\+)$", "$1$1") + "\"";

        static string Arguments(string serial, ScrcpyOptions options, string phoneName) =>
            options.AudioOnly ? "-s " + serial + " --no-window --no-video --no-control --require-audio --audio-source=output --audio-codec=raw --audio-buffer=50"
                : options.App != null ? "-s " + serial + " --new-display --flex-display --display-ime-policy=local --no-audio --start-app=" + options.App
                    + " --port=" + (27200 + appWindows++ % 100) + " --window-title=" + Quoted(options.Title)
                : "-s " + serial + " --video-bit-rate=" + options.VideoBitrate
                + (options.MaxFps > 0 ? " --max-fps=" + options.MaxFps : "")
                + (options.MaxSize > 0 ? " --max-size=" + options.MaxSize : "")
                + " --audio-codec=raw --audio-buffer=" + options.AudioDelayMs + " --audio-output-buffer=20"
                + " --screen-off-timeout=86400"
                + (options.TurnScreenOff ? " --turn-screen-off" : "")
                + (options.RecordPath != null ? " --record=\"" + Regex.Replace(options.RecordPath, @"(\\+)$", "$1$1") + "\"" : "")
                + " --window-title=" + Quoted(phoneName);

        public void Focus()
        {
            if (ProcessId == null) return;
            engine.Refresh();
            var window = engine.MainWindowHandle;
            if (window == IntPtr.Zero) return;
            if (IsIconic(window)) ShowWindow(window, 9);
            SetForegroundWindow(window);
        }

        public void Kill()
        {
            var process = engine;
            engine = null;
            if (process == null) return;
            try
            {
                if (!recording) process.Kill();
                else
                {
                    process.Refresh();
                    process.CloseMainWindow();
                    Task.Delay(5000).ContinueWith(waited =>
                    {
                        try
                        {
                            process.Kill();
                        }
                        catch (Exception error) when (error is InvalidOperationException || error is Win32Exception)
                        {
                            Log.Write("scrcpy had already finished the recording: " + Log.Describe(error));
                        }
                    });
                }
            }
            catch (Exception error) when (error is InvalidOperationException || error is Win32Exception)
            {
                Log.Write("scrcpy was already stopping: " + Log.Describe(error));
            }
        }
    }
}
