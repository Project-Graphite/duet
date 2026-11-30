using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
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
    }

    sealed class ScrcpyProcess
    {
        public const string Version = "5.0.1";
        static string ScrcpyPath => Path.Combine(Adb.EngineDir, "scrcpy.exe");

        readonly Action<Action> onUi;
        Process engine;

        public ScrcpyProcess(Action<Action> onUi)
        {
            this.onUi = onUi;
        }

        public bool Running => engine != null;

        public Task Stopped { get; private set; } = Task.FromResult(true);

        public void Launch(string serial, Settings settings, string phoneName, Action<bool, string> exited) =>
            Launch(serial, new ScrcpyOptions
            {
                VideoBitrate = settings.VideoBitrateMbps + "M",
                MaxFps = settings.FrameRateLimit,
                MaxSize = settings.MaxSize,
                AudioDelayMs = settings.AudioDelayMs,
                TurnScreenOff = settings.TurnScreenOff
            }, phoneName, exited);

        public void Launch(string serial, ScrcpyOptions options, string phoneName, Action<bool, string> exited)
        {
            var process = new Process
            {
                StartInfo = new ProcessStartInfo(ScrcpyPath, Arguments(serial, options, phoneName))
                {
                    CreateNoWindow = true,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    WorkingDirectory = Adb.EngineDir,
                    EnvironmentVariables = { [Adb.ServerPortVariable] = Adb.ServerPort }
                },
                EnableRaisingEvents = true
            };
            var lastError = "";
            var done = new TaskCompletionSource<bool>();
            process.OutputDataReceived += (s, e) => { if (e.Data != null) Log.Write("scrcpy: " + e.Data.Replace(serial, Log.Masked(serial))); };
            process.ErrorDataReceived += (s, e) => { if (e.Data == null) return; Log.Write("scrcpy: " + e.Data.Replace(serial, Log.Masked(serial))); if (e.Data.StartsWith("ERROR")) lastError = e.Data; };
            var started = DateTime.UtcNow;
            process.Exited += (s, e) =>
            {
                process.WaitForExit();
                done.TrySetResult(true);
                onUi(() =>
                {
                    var exitCode = process.ExitCode;
                    process.Dispose();
                    if (engine != process) return;
                    engine = null;
                    exited(exitCode != 0 && DateTime.UtcNow - started < TimeSpan.FromSeconds(5), lastError.Length > 0 ? lastError : "scrcpy exited with code " + exitCode + ".");
                });
            };
            process.Start();
            Stopped = done.Task;
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
            engine = process;
        }

        static string Arguments(string serial, ScrcpyOptions options, string phoneName) =>
            "-s " + serial + " --video-bit-rate=" + options.VideoBitrate
                + (options.MaxFps > 0 ? " --max-fps=" + options.MaxFps : "")
                + (options.MaxSize > 0 ? " --max-size=" + options.MaxSize : "")
                + " --audio-codec=raw --audio-buffer=" + options.AudioDelayMs + " --audio-output-buffer=20"
                + (options.TurnScreenOff ? " --turn-screen-off" : "")
                + " --window-title=\"" + Regex.Replace(phoneName.Replace("\"", "'"), @"(\\+)$", "$1$1") + "\"";

        public void Kill()
        {
            var process = engine;
            engine = null;
            if (process == null) return;
            try
            {
                process.Kill();
            }
            catch (Exception error) when (error is InvalidOperationException || error is Win32Exception)
            {
                Log.Write("scrcpy was already stopping: " + Log.Describe(error));
            }
        }
    }
}
