using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;
using NAudio.Wave;

namespace AppVolumeController.Services;

public sealed record SessionInfo(string Id, string Key, string Name, string? Path, AudioSessionControl Control, string DeviceId);

public sealed record OutputDeviceInfo(string Id, string Name, bool IsDefault)
{
    public string DisplayName => IsDefault ? $"{Name} (Default)" : Name;
    public string Glyph => Name.ToLowerInvariant() switch
    {
        var text when text.Contains("head") || text.Contains("earbud") || text.Contains("airpods") => "\uE7F6",
        var text when text.Contains("monitor") || text.Contains("display") || text.Contains("hdmi") || text.Contains("nvidia") => "\uE7F4",
        _ => "\uE767"
    };
    public override string ToString() => DisplayName;
}

public enum TestSoundKind
{
    Chime,
    StereoLeftRight
}

public sealed class AudioService : IDisposable
{
    private readonly MMDeviceEnumerator enumerator = new();
    private readonly Dictionary<string, MMDevice> devices = new(StringComparer.Ordinal);
    private readonly HashSet<string> unavailableLists = new(StringComparer.Ordinal);
    public int ReadableOutputs => OutputDevices.Count - unavailableLists.Count;

    public string DescribeApps(string deviceId)
    {
        var names = Sessions.Where(s => s.DeviceId == deviceId).Select(s => s.Name)
            .Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.CurrentCultureIgnoreCase).ToList();
        if (unavailableLists.Contains(deviceId)) names.Add("App list unavailable");
        return names.Count > 0 ? string.Join(" · ", names) : "No apps connected";
    }

    internal bool TryReadOutput(string deviceId, out ChannelState state)
    {
        state = default;
        if (!devices.TryGetValue(deviceId, out var device)) return false;
        try
        {
            var volume = device.AudioEndpointVolume;
            state = new(volume.MasterVolumeLevelScalar, volume.Mute);
            return true;
        }
        catch { return false; }
    }

    internal bool TryChangeOutput(string deviceId, int? volume, bool? mute)
    {
        if (!devices.TryGetValue(deviceId, out var device)) return false;
        try
        {
            if (mute.HasValue) device.AudioEndpointVolume.Mute = mute.Value;
            else if (volume.HasValue) device.AudioEndpointVolume.MasterVolumeLevelScalar = Math.Clamp(volume.Value, 0, 100) / 100f;
            return true;
        }
        catch { return false; }
    }

    internal (float Left, float Right)? ReadOutputPeak(string deviceId)
    {
        if (!devices.TryGetValue(deviceId, out var device)) return null;
        try
        {
            var meter = device.AudioMeterInformation;
            if (meter.PeakValues.Count >= 2) return (meter.PeakValues[0], meter.PeakValues[1]);
            float mono = meter.MasterPeakValue;
            return (mono, mono);
        }
        catch { return null; }
    }

    private readonly Dictionary<int, (string Key, string Name, string? Path)> processCache = new();
    // Each short test keeps a separate endpoint reference while device scans continue.
    private sealed class TestPlayback(MMDevice device, WasapiOut output) : IDisposable
    {
        private int disposed;
        public void Dispose()
        {
            if (Interlocked.Exchange(ref disposed, 1) != 0) return;
            try { output.Dispose(); }
            finally { device.Dispose(); }
        }
    }
    private TestPlayback? testOutput;

    public List<SessionInfo> Sessions { get; } = new();
    public List<OutputDeviceInfo> OutputDevices { get; } = new();
    public MMDevice? Master { get; private set; }
    public string? Error { get; private set; }
    public bool IncompleteScan { get; private set; }

    public static string FriendlyName(string key, string fallback, string? executablePath = null)
    {
        switch (key.ToLowerInvariant())
        {
            case "blackdesert64" or "blackdesert":
                return "Black Desert Online";
            case "discord":
                return "Discord";
            case "system":
                return "System sounds";
        }
        if (!string.IsNullOrWhiteSpace(executablePath))
        {
            try
            {
                var info = FileVersionInfo.GetVersionInfo(executablePath);
                if (!string.IsNullOrWhiteSpace(info.FileDescription))
                    return info.FileDescription.Trim();
            }
            catch { }
        }
        return key.ToLowerInvariant() switch
        {
            "msedge" => "Microsoft Edge",
            "chrome" => "Google Chrome",
            "firefox" => "Mozilla Firefox",
            "brave" => "Brave",
            "opera" => "Opera",
            "spotify" => "Spotify",
            "obs64" or "obs32" => "OBS Studio",
            "vlc" => "VLC media player",
            "steam" => "Steam",
            "teams" or "ms-teams" => "Microsoft Teams",
            "slack" => "Slack",
            "zoom" => "Zoom",
            "applemusic" => "Apple Music",
            "itunes" => "iTunes",
            _ => fallback
        };
    }

    public void Scan()
    {
        Clear();
        Error = null;
        IncompleteScan = false;
        try { Master = enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia); }
        catch (Exception e) { Error = e.Message; }

        string? defaultId = Master?.ID;
        var activePids = new HashSet<int>();

        try
        {
            foreach (var device in enumerator.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active))
            {
                string id;
                try
                {
                    id = device.ID;
                    string name = device.FriendlyName;
                    devices.Add(id, device);
                    OutputDevices.Add(new(id, name, string.Equals(id, defaultId, StringComparison.OrdinalIgnoreCase)));
                }
                catch (Exception ex)
                {
                    device.Dispose();
                    Error ??= ex.Message;
                    continue;
                }

                try
                {
                    var sessions = device.AudioSessionManager.Sessions;
                    if (sessions == null)
                    {
                        unavailableLists.Add(id);
                        Error ??= "Windows did not return an audio session list.";
                        continue;
                    }
                    for (int i = 0; i < sessions.Count; i++)
                    {
                        var session = sessions[i];
                        try
                        {
                            if (session.State == AudioSessionState.AudioSessionStateExpired)
                            {
                                session.Dispose();
                                continue;
                            }
                            string key = "system", name = "System sounds";
                            string? path = null;
                            if (!session.IsSystemSoundsSession)
                            {
                                int pid = (int)session.GetProcessID;
                                activePids.Add(pid);
                                if (!processCache.TryGetValue(pid, out var cached))
                                {
                                    key = "process-" + pid;
                                    name = "Application " + pid;
                                    try
                                    {
                                        using var process = Process.GetProcessById(pid);
                                        key = process.ProcessName.ToLowerInvariant();
                                        name = process.ProcessName;
                                        try { path = process.MainModule?.FileName; } catch { }
                                    }
                                    catch { }
                                    name = FriendlyName(key, name, path);
                                    cached = (key, name, path);
                                    processCache[pid] = cached;
                                }
                                (key, name, path) = cached;
                            }
                            else
                            {
                                name = FriendlyName(key, name);
                            }
                            Sessions.Add(new(id + "|" + session.GetSessionInstanceIdentifier, key, name, path, session, id));
                        }
                        catch (Exception e)
                        {
                            Error ??= e.Message;
                            unavailableLists.Add(id);
                            session.Dispose();
                        }
                    }
                }
                catch (Exception e) { unavailableLists.Add(id); Error ??= e.Message; }
            }
        }
        catch (Exception e) { Error ??= e.Message; }

        IncompleteScan |= Error != null;
        foreach (int stalePid in processCache.Keys.Where(pid => !activePids.Contains(pid)).ToList())
            processCache.Remove(stalePid);
    }

    public bool SetDefaultOutputDevice(string deviceId)
    {
        if (string.IsNullOrWhiteSpace(deviceId)) return false;
        object? policyConfigObject = null;
        try
        {
            var clsid = new Guid("870af99c-171d-4f9e-af0d-e63df40c2bc9");
            var type = Type.GetTypeFromCLSID(clsid, throwOnError: true)!;
            policyConfigObject = Activator.CreateInstance(type)!;

            if (policyConfigObject is IPolicyConfig config)
            {
                Marshal.ThrowExceptionForHR(config.SetDefaultEndpoint(deviceId, Role.Console));
                Marshal.ThrowExceptionForHR(config.SetDefaultEndpoint(deviceId, Role.Multimedia));
                Marshal.ThrowExceptionForHR(config.SetDefaultEndpoint(deviceId, Role.Communications));
                return true;
            }
            if (policyConfigObject is IPolicyConfigVista vistaConfig)
            {
                Marshal.ThrowExceptionForHR(vistaConfig.SetDefaultEndpoint(deviceId, Role.Console));
                Marshal.ThrowExceptionForHR(vistaConfig.SetDefaultEndpoint(deviceId, Role.Multimedia));
                Marshal.ThrowExceptionForHR(vistaConfig.SetDefaultEndpoint(deviceId, Role.Communications));
                return true;
            }
            return false;
        }
        finally
        {
            if (policyConfigObject != null && Marshal.IsComObject(policyConfigObject))
                Marshal.ReleaseComObject(policyConfigObject);
        }
    }

    public void PlayTestSound(TestSoundKind kind, string? deviceId = null)
    {
        StopTestSound();
        var target = string.IsNullOrWhiteSpace(deviceId)
            ? enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia)
            : enumerator.GetDevice(deviceId);
        WasapiOut output;
        try { output = new WasapiOut(target, AudioClientShareMode.Shared, false, 60); }
        catch { target.Dispose(); throw; }
        var playback = new TestPlayback(target, output);
        try
        {
            output.PlaybackStopped += (_, _) =>
            {
                Interlocked.CompareExchange(ref testOutput, null, playback);
                playback.Dispose();
            };
            testOutput = playback;
            output.Init(CreateTestWaveProvider(kind));
            output.Play();
        }
        catch
        {
            Interlocked.CompareExchange(ref testOutput, null, playback);
            playback.Dispose();
            throw;
        }
    }

    public void StopTestSound() => Interlocked.Exchange(ref testOutput, null)?.Dispose();

    internal static IWaveProvider CreateTestWaveProvider(TestSoundKind kind) => new SynthesizedTestWaveProvider(kind);

    private void Clear()
    {
        foreach (var s in Sessions) s.Control.Dispose();
        Sessions.Clear();
        OutputDevices.Clear();
        foreach (var d in devices.Values) d.Dispose();
        unavailableLists.Clear();
        devices.Clear();
        Master?.Dispose();
        Master = null;
    }

    public void Dispose()
    {
        StopTestSound();
        Clear();
        enumerator.Dispose();
    }

    private sealed class SynthesizedTestWaveProvider : IWaveProvider
    {
        private const int SampleRate = 44100;
        private readonly short[] stereoSamples;
        private int position;

        public WaveFormat WaveFormat { get; } = new(SampleRate, 16, 2);

        public SynthesizedTestWaveProvider(TestSoundKind kind)
        {
            double durationSeconds = kind == TestSoundKind.StereoLeftRight ? 1.25 : 0.65;
            int frames = (int)(SampleRate * durationSeconds);
            stereoSamples = new short[frames * 2];

            for (int i = 0; i < frames; i++)
            {
                double t = (double)i / SampleRate;
                double left = 0, right = 0;

                if (kind == TestSoundKind.Chime)
                {
                    // Two-note pleasant harmonic chime (C5 -> G5/C6)
                    double note1 = t < 0.55 ? Envelope(t, 0.01, 0.54) * (Math.Sin(2 * Math.PI * 523.25 * t) * 0.7 + Math.Sin(2 * Math.PI * 1046.50 * t) * 0.3) : 0;
                    double note2 = t >= 0.16 ? Envelope(t - 0.16, 0.01, 0.48) * (Math.Sin(2 * Math.PI * 659.25 * (t - 0.16)) * 0.55 + Math.Sin(2 * Math.PI * 783.99 * (t - 0.16)) * 0.45) : 0;
                    double sample = (note1 + note2) * 0.28;
                    left = right = sample;
                }
                else
                {
                    // Left speaker tone (0.00s - 0.55s), then Right speaker tone (0.65s - 1.20s)
                    if (t < 0.55)
                    {
                        double env = Envelope(t, 0.015, 0.52);
                        left = env * (Math.Sin(2 * Math.PI * 523.25 * t) * 0.75 + Math.Sin(2 * Math.PI * 1046.50 * t) * 0.25) * 0.32;
                    }
                    else if (t >= 0.65 && t < 1.20)
                    {
                        double rt = t - 0.65;
                        double env = Envelope(rt, 0.015, 0.52);
                        right = env * (Math.Sin(2 * Math.PI * 659.25 * rt) * 0.75 + Math.Sin(2 * Math.PI * 1318.51 * rt) * 0.25) * 0.32;
                    }
                }

                stereoSamples[i * 2] = (short)Math.Clamp(left * short.MaxValue, short.MinValue, short.MaxValue);
                stereoSamples[i * 2 + 1] = (short)Math.Clamp(right * short.MaxValue, short.MinValue, short.MaxValue);
            }
        }

        private static double Envelope(double t, double attack, double duration)
        {
            if (t < 0 || t >= duration) return 0;
            double fadeIn = t < attack ? t / attack : 1.0;
            double fadeOut = Math.Pow(1.0 - (t / duration), 1.8);
            return fadeIn * fadeOut;
        }

        public int Read(byte[] buffer, int offset, int count)
        {
            int remainingSamples = stereoSamples.Length - position;
            if (remainingSamples <= 0) return 0;
            int samplesToCopy = Math.Min(count / 2, remainingSamples);
            Buffer.BlockCopy(stereoSamples, position * 2, buffer, offset, samplesToCopy * 2);
            position += samplesToCopy;
            return samplesToCopy * 2;
        }
    }

    [ComImport]
    [Guid("f8679f50-850a-41cf-9c72-430f290290c8")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPolicyConfig
    {
        [PreserveSig] int GetMixFormat([MarshalAs(UnmanagedType.LPWStr)] string wszDeviceId, IntPtr ppFormat);
        [PreserveSig] int GetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string wszDeviceId, int bDefault, IntPtr ppFormat);
        [PreserveSig] int ResetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string wszDeviceId);
        [PreserveSig] int SetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string wszDeviceId, IntPtr pEndpointFormat, IntPtr mixFormat);
        [PreserveSig] int GetProcessingPeriod([MarshalAs(UnmanagedType.LPWStr)] string wszDeviceId, int bDefault, IntPtr pmftDefaultPeriod, IntPtr pmftMinimumPeriod);
        [PreserveSig] int SetProcessingPeriod([MarshalAs(UnmanagedType.LPWStr)] string wszDeviceId, IntPtr pmftPeriod);
        [PreserveSig] int GetShareMode([MarshalAs(UnmanagedType.LPWStr)] string wszDeviceId, IntPtr pMode);
        [PreserveSig] int SetShareMode([MarshalAs(UnmanagedType.LPWStr)] string wszDeviceId, IntPtr mode);
        [PreserveSig] int GetPropertyValue([MarshalAs(UnmanagedType.LPWStr)] string wszDeviceId, int bFxStore, IntPtr key, IntPtr pv);
        [PreserveSig] int SetPropertyValue([MarshalAs(UnmanagedType.LPWStr)] string wszDeviceId, int bFxStore, IntPtr key, IntPtr pv);
        [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string wszDeviceId, Role eRole);
        [PreserveSig] int SetEndpointVisibility([MarshalAs(UnmanagedType.LPWStr)] string wszDeviceId, int bVisible);
    }

    [ComImport]
    [Guid("568b9108-44bf-40b4-9006-86afe5b5a620")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPolicyConfigVista
    {
        [PreserveSig] int GetMixFormat([MarshalAs(UnmanagedType.LPWStr)] string wszDeviceId, IntPtr ppFormat);
        [PreserveSig] int GetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string wszDeviceId, int bDefault, IntPtr ppFormat);
        [PreserveSig] int SetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string wszDeviceId, IntPtr pEndpointFormat, IntPtr mixFormat);
        [PreserveSig] int GetProcessingPeriod([MarshalAs(UnmanagedType.LPWStr)] string wszDeviceId, int bDefault, IntPtr pmftDefaultPeriod, IntPtr pmftMinimumPeriod);
        [PreserveSig] int SetProcessingPeriod([MarshalAs(UnmanagedType.LPWStr)] string wszDeviceId, IntPtr pmftPeriod);
        [PreserveSig] int GetShareMode([MarshalAs(UnmanagedType.LPWStr)] string wszDeviceId, IntPtr pMode);
        [PreserveSig] int SetShareMode([MarshalAs(UnmanagedType.LPWStr)] string wszDeviceId, IntPtr mode);
        [PreserveSig] int GetPropertyValue([MarshalAs(UnmanagedType.LPWStr)] string wszDeviceId, int bFxStore, IntPtr key, IntPtr pv);
        [PreserveSig] int SetPropertyValue([MarshalAs(UnmanagedType.LPWStr)] string wszDeviceId, int bFxStore, IntPtr key, IntPtr pv);
        [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string wszDeviceId, Role eRole);
        [PreserveSig] int SetEndpointVisibility([MarshalAs(UnmanagedType.LPWStr)] string wszDeviceId, int bVisible);
    }
}
