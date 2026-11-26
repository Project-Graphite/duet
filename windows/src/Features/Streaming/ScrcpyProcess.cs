using System;
using System.Diagnostics;
using System.IO;

namespace Duet
{
    sealed class ScrcpyProcess
    {
        readonly Action<Action> onUi;
        Process engine;

        public ScrcpyProcess(Action<Action> onUi)
        {
            this.onUi = onUi;
        }

        public void Launch(StreamMode mode, string serial, Settings settings, string phoneName, Action<bool, string> exited)
        {
            var process = new Process
            {
                StartInfo = new ProcessStartInfo(Engine.ScrcpyPath, Arguments(mode, serial, settings, phoneName))
                {
                    CreateNoWindow = true,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    WorkingDirectory = Path.GetDirectoryName(Engine.ScrcpyPath),
                    EnvironmentVariables = { [Engine.AdbServerPortVariable] = Engine.AdbServerPort }
                },
                EnableRaisingEvents = true
            };
            var lastError = "";
            process.OutputDataReceived += (s, e) => { if (e.Data != null) Log.Write("scrcpy: " + e.Data); };
            process.ErrorDataReceived += (s, e) => { if (e.Data == null) return; Log.Write("scrcpy: " + e.Data); if (e.Data.StartsWith("ERROR")) lastError = e.Data; };
            var started = DateTime.UtcNow;
            process.Exited += (s, e) =>
            {
                process.WaitForExit();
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
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
            engine = process;
        }

        static string Arguments(StreamMode mode, string serial, Settings settings, string phoneName)
        {
            var audio = " --audio-codec=raw --audio-buffer=" + settings.AudioDelayMs + " --audio-output-buffer=20";
            if (mode == StreamMode.Audio) return "-s " + serial + " --no-video --no-control --no-window" + audio;
            return "-s " + serial + " --video-bit-rate=" + settings.VideoBitrateMbps + "M"
                + (settings.FrameRateLimit > 0 ? " --max-fps=" + settings.FrameRateLimit : "")
                + (settings.MaxSize > 0 ? " --max-size=" + settings.MaxSize : "")
                + audio
                + (settings.TurnScreenOff ? " --turn-screen-off" : "")
                + " --window-title=\"" + phoneName.Replace("\"", "'") + "\"";
        }

        public void Kill()
        {
            var process = engine;
            engine = null;
            if (process == null) return;
            try
            {
                process.Kill();
            }
            catch (InvalidOperationException) when (process.HasExited)
            {
                return;
            }
            process.WaitForExit(2000);
        }
    }
}
