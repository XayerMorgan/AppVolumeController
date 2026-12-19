using System.Diagnostics;
using AppVolumeController.Services;
using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;
using NAudio.Wave;

namespace AudioCheck;

internal static class LiveCheck
{
    private sealed class Silence : IWaveProvider
    {
        public WaveFormat WaveFormat { get; } = new(44100, 16, 2);

        public int Read(byte[] buffer, int offset, int count)
        {
            Array.Clear(buffer, offset, count);
            return count;
        }
    }

    // This process owns the silent stream. It never loads the user's mixer preferences.
    // EOF also releases the stream if the controlling process exits unexpectedly.
    internal static int RunSource()
    {
        using var devices = new MMDeviceEnumerator();
        using var device = devices.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
        using var output = new WasapiOut(device, AudioClientShareMode.Shared, false, 80);
        output.Init(new Silence());
        output.Play();
        var session = device.AudioSessionManager.AudioSessionControl;
        if (session.GetProcessID != Environment.ProcessId) return 1;
        var volume = session.SimpleAudioVolume;
        var original = (volume.Volume, volume.Mute);
        try
        {
            Console.WriteLine("ready");
            Console.Out.Flush();
            Console.In.ReadLineAsync().Wait(TimeSpan.FromSeconds(20));
        }
        finally
        {
            // Backstop if the controller loses access before it can restore the test session.
            if (volume.Volume != original.Volume) volume.Volume = original.Volume;
            if (volume.Mute != original.Mute) volume.Mute = original.Mute;
        }
        return 0;
    }

    internal static int Run(Action<string> report)
    {
        using var source = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, "--silent-source")
        {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardInput = true, RedirectStandardOutput = true
        }) ?? throw new InvalidOperationException("The silent test process could not start.");
        try
        {
            if (source.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(6)).GetAwaiter().GetResult() != "ready")
                throw new InvalidOperationException("Could not open a silent stream. Check the default playback device.");
            report("Silent playback started in a separate process.");
            using var audio = new AudioService();
            SessionInfo? target = null;
            for (int attempt = 0; attempt < 6 && target == null; attempt++)
            {
                if (attempt > 0) Thread.Sleep(350);
                audio.Scan();
                if (source.HasExited) throw new InvalidOperationException("Silent playback ended early.");
                target = audio.Sessions.FirstOrDefault(s => s.Control.GetProcessID == source.Id &&
                    s.Control.State == AudioSessionState.AudioSessionStateActive);
            }
            report($"App lists readable on {audio.ReadableOutputs} of {audio.OutputDevices.Count} outputs.");
            if (target == null)
            {
                if (audio.OutputDevices.Count > 0 && audio.ReadableOutputs == 0 && audio.Sessions.Count == 0)
                {
                    report("Windows did not provide app lists. Run AudioCheck from your signed-in Windows desktop.");
                    return 2;
                }
                throw new InvalidOperationException("The mixer did not discover the active test process.");
            }
            report("The mixer found the silent process by its Windows process ID.");
            var control = target.Control.SimpleAudioVolume;
            var original = (control.Volume, control.Mute);
            float testGain = original.Volume < 0.5f ? 0.63f : 0.37f;
            try
            {
                control.Volume = testGain;
                control.Mute = !original.Mute;
                // An independent scan must see the same session and changes.
                using var reader = new AudioService();
                var changed = Read(reader, source, target.Id);
                if (Math.Abs(changed.Volume - testGain) > 0.001f || changed.Mute == original.Mute)
                    throw new InvalidOperationException("The second scan did not see both changes.");
                report("A fresh scan confirmed both volume and mute changes.");
            }
            finally
            {
                try { control.Volume = original.Volume; }
                finally { control.Mute = original.Mute; }
            }
            var restored = Read(audio, source, target.Id);
            if (Math.Abs(restored.Volume - original.Volume) > 0.001f || restored.Mute != original.Mute)
                throw new InvalidOperationException("Restoration could not be verified.");
            report("The original test volume and mute state were restored and verified.");
            return 0;
        }
        finally
        {
            source.StandardInput.Close();
            if (!source.WaitForExit(4000))
            {
                source.Kill();
                throw new TimeoutException("The silent test process did not close in time.");
            }
            if (source.ExitCode != 0) throw new InvalidOperationException("Silent playback failed. Check the default playback device.");
        }
    }

    private static (float Volume, bool Mute) Read(AudioService audio, Process source, string id)
    {
        audio.Scan();
        var session = audio.Sessions.FirstOrDefault(s => s.Id == id && s.Control.GetProcessID == source.Id);
        if (session == null || source.HasExited) throw new InvalidOperationException("The test session disconnected.");
        var control = session.Control.SimpleAudioVolume;
        return (control.Volume, control.Mute);
    }
}
