using NAudio.CoreAudioApi;
using NAudio.Wave;
using Sonora.Models;

namespace Sonora.Audio;

public sealed class AudioEngine : IDisposable
{
    private static readonly Guid IeeeFloatSubFormat = new("00000003-0000-0010-8000-00aa00389b71");

    private MMDeviceEnumerator? _enumerator;
    private MMDevice? _inputDevice;
    private MMDevice? _outputDevice;
    private AudioEndpointVolume? _inputVolume;
    private AudioEndpointVolume? _outputVolume;
    private WasapiLoopbackCapture? _capture;
    private WasapiOut? _output;
    private FloatRingBuffer? _ring;
    private EqProcessor? _eq;
    private Limiter? _limiter;
    private SpectrumAnalyzer? _spectrum;
    private SonoraWaveProvider? _provider;
    private float[] _captureFloat = Array.Empty<float>();
    private readonly object _sync = new();
    private Preset? _preset;
    private double _masterVolume = 0.85;
    private bool _bypass;
    private bool _disposed;

    public event EventHandler<string>? Faulted;

    public bool IsRunning { get; private set; }
    public int InputSampleRate { get; private set; }
    public int OutputSampleRate { get; private set; }
    public int InputChannels { get; private set; }
    public int OutputChannels { get; private set; }
    public double LatencyMs { get; private set; }
    public float PeakL => _provider?.PeakL ?? 0;
    public float PeakR => _provider?.PeakR ?? 0;
    public double FillMs => _provider?.FillMs ?? 0;
    public long Underruns => _provider?.Underruns ?? 0;
    public string InputFormatText => InputSampleRate == 0 ? "—" : $"{InputSampleRate / 1000.0:0.#} kHz · {InputChannels} ch";
    public string OutputFormatText => OutputSampleRate == 0 ? "—" : $"{OutputSampleRate / 1000.0:0.#} kHz · {OutputChannels} ch";

    public void Start(AudioDeviceInfo input, AudioDeviceInfo output, int bufferMode, Preset preset,
        double masterVolume, bool bypass)
    {
        if (IsRunning) Stop();

        _preset = preset.Clone();
        _masterVolume = Math.Clamp(masterVolume, 0, 1.5);
        _bypass = bypass;

        var (targetMs, latencyMs, _) = bufferMode switch
        {
            0 => (45, 35, 30),
            2 => (140, 100, 80),
            _ => (85, 60, 50)
        };

        try
        {
            _enumerator = new MMDeviceEnumerator();
            _inputDevice = _enumerator.GetDevice(input.Id);
            _outputDevice = _enumerator.GetDevice(output.Id);

            try
            {
                _inputVolume = _inputDevice.AudioEndpointVolume;
                _outputVolume = _outputDevice.AudioEndpointVolume;
                // Keep the taskbar (virtual endpoint) and the physical output in sync.
                _inputVolume.MasterVolumeLevelScalar = _outputVolume.MasterVolumeLevelScalar;
                _inputVolume.Mute = _outputVolume.Mute;
            }
            catch
            {
                _inputVolume = null;
                _outputVolume = null;
            }

            _capture = new WasapiLoopbackCapture(_inputDevice);

            var inFormat = _capture.WaveFormat;
            InputSampleRate = inFormat.SampleRate;
            InputChannels = inFormat.Channels;

            var outFormat = _outputDevice.AudioClient.MixFormat;
            OutputSampleRate = outFormat.SampleRate;
            OutputChannels = outFormat.Channels;

            _ring = new FloatRingBuffer(Math.Max(InputSampleRate * 6, 262144));
            _eq = new EqProcessor();
            _eq.Configure(InputSampleRate);
            _limiter = new Limiter(InputSampleRate);
            _spectrum = new SpectrumAnalyzer();
            _spectrum.Configure(InputSampleRate);

            _provider = new SonoraWaveProvider(_ring, InputSampleRate, outFormat, _eq, _limiter, _spectrum, targetMs);
            _output = new WasapiOut(_outputDevice, AudioClientShareMode.Shared, true, latencyMs);
            _output.PlaybackStopped += OnPlaybackStopped;
            _output.Init(_provider);

            _capture.DataAvailable += OnDataAvailable;
            _capture.StartRecording();
            _output.Play();

            IsRunning = true;
            LatencyMs = latencyMs + targetMs + 20;

            ApplyPresetInternal(_preset);
        }
        catch (Exception ex)
        {
            Stop();
            throw new AudioEngineException("无法启动音频引擎：" + ex.Message, ex);
        }
    }

    public void Stop()
    {
        IsRunning = false;
        try { if (_capture != null) { _capture.DataAvailable -= OnDataAvailable; _capture.StopRecording(); } } catch { }
        try { if (_output != null) { _output.PlaybackStopped -= OnPlaybackStopped; _output.Stop(); } } catch { }

        _capture?.Dispose();
        _output?.Dispose();
        _inputVolume?.Dispose();
        _outputVolume?.Dispose();
        _inputDevice?.Dispose();
        _outputDevice?.Dispose();
        _enumerator?.Dispose();

        _inputVolume = null;
        _outputVolume = null;
        _capture = null;
        _output = null;
        _inputDevice = null;
        _outputDevice = null;
        _enumerator = null;
        _provider = null;
        _ring = null;
        _eq = null;
        _limiter = null;
        _spectrum = null;
        InputSampleRate = 0;
        OutputSampleRate = 0;
        InputChannels = 0;
        OutputChannels = 0;
        LatencyMs = 0;
    }

    public void ApplyPreset(Preset preset)
    {
        _preset = preset.Clone();
        ApplyPresetInternal(_preset);
    }

    private void ApplyPresetInternal(Preset? preset)
    {
        lock (_sync)
        {
            if (_eq == null || _limiter == null || preset == null) return;
            if (_bypass)
            {
                _eq.SetBypass(true);
                _limiter.Enabled = false;
                return;
            }

            var masterDb = _masterVolume <= 0.0001 ? -60 : 20 * Math.Log10(_masterVolume);
            _eq.SetTargets(preset.Gains, preset.PreampDb, preset.MasterGainDb + masterDb);
            _limiter.Enabled = preset.Limiter;
        }
    }

    public void SetMasterVolume(double volume)
    {
        _masterVolume = Math.Clamp(volume, 0, 1.5);
        ApplyPresetInternal(_preset);
    }

    public void SetBypass(bool bypass)
    {
        _bypass = bypass;
        ApplyPresetInternal(_preset);
    }

    /// <summary>
    /// Mirrors the taskbar / virtual-cable volume to the physical output endpoint.
    /// The taskbar keeps controlling the default endpoint (the virtual cable), so
    /// this keeps the audible output at the same level.
    /// </summary>
    public void SyncVolumeFromInput()
    {
        if (_inputVolume == null || _outputVolume == null) return;
        try
        {
            var volume = _inputVolume.MasterVolumeLevelScalar;
            if (Math.Abs(volume - _outputVolume.MasterVolumeLevelScalar) > 0.005)
                _outputVolume.MasterVolumeLevelScalar = volume;

            var mute = _inputVolume.Mute;
            if (mute != _outputVolume.Mute)
                _outputVolume.Mute = mute;
        }
        catch { }
    }

    public float[] GetSpectrum(int bars = 56)
    {
        var values = _spectrum?.Compute(bars) ?? new float[bars];
        return (float[])values.Clone();
    }

    private void OnDataAvailable(object? sender, WaveInEventArgs e)
    {
        var ring = _ring;
        var capture = _capture;
        if (ring == null || capture == null) return;

        var format = capture.WaveFormat;
        var channels = format.Channels;
        if (channels < 1) return;

        var frames = e.BytesRecorded / format.BlockAlign;
        if (frames <= 0) return;

        var samples = frames * channels;
        if (_captureFloat.Length < samples) _captureFloat = new float[samples];

        if (IsFloat(format) && format.BitsPerSample == 32)
        {
            Buffer.BlockCopy(e.Buffer, 0, _captureFloat, 0, samples * 4);
        }
        else if (format.BitsPerSample == 16)
        {
            for (var i = 0; i < samples; i++)
                _captureFloat[i] = BitConverter.ToInt16(e.Buffer, i * 2) / 32768f;
        }
        else if (format.BitsPerSample == 24)
        {
            for (var i = 0; i < samples; i++)
            {
                var o = i * 3;
                var v = e.Buffer[o] | (e.Buffer[o + 1] << 8) | (e.Buffer[o + 2] << 16);
                if ((v & 0x800000) != 0) v |= unchecked((int)0xFF000000);
                _captureFloat[i] = v / 8388608f;
            }
        }
        else if (format.BitsPerSample == 32)
        {
            for (var i = 0; i < samples; i++)
                _captureFloat[i] = BitConverter.ToInt32(e.Buffer, i * 4) / 2147483648f;
        }
        else
        {
            return;
        }

        if (channels == 2)
        {
            ring.Write(_captureFloat.AsSpan(0, frames * 2));
        }
        else if (channels == 1)
        {
            var stereo = new float[frames * 2];
            for (var i = 0; i < frames; i++)
            {
                stereo[i * 2] = _captureFloat[i];
                stereo[i * 2 + 1] = _captureFloat[i];
            }
            ring.Write(stereo);
        }
        else
        {
            var stereo = new float[frames * 2];
            for (var i = 0; i < frames; i++)
            {
                stereo[i * 2] = _captureFloat[i * channels];
                stereo[i * 2 + 1] = _captureFloat[i * channels + 1];
            }
            ring.Write(stereo);
        }
    }

    private static bool IsFloat(WaveFormat format)
    {
        if (format.Encoding == WaveFormatEncoding.IeeeFloat) return true;
        return format is WaveFormatExtensible ext && ext.SubFormat == IeeeFloatSubFormat;
    }

    private void OnPlaybackStopped(object? sender, StoppedEventArgs e)
    {
        if (e.Exception != null && IsRunning)
            Faulted?.Invoke(this, e.Exception.Message);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Stop();
    }
}

public sealed class AudioEngineException : Exception
{
    public AudioEngineException(string message, Exception? inner = null) : base(message, inner) { }
}
