using NAudio.Dsp;

namespace Sonora.Audio;

public sealed class SpectrumAnalyzer
{
    private const int FftSize = 2048;
    private const int FftLog = 11;
    private readonly float[] _history = new float[FftSize];
    private readonly float[] _window = new float[FftSize];
    private readonly Complex[] _complex = new Complex[FftSize];
    private readonly float[] _mags = new float[FftSize / 2];
    private readonly object _sync = new();
    private int _position;
    private double _sampleRate = 48000;
    private float[] _smoothed = Array.Empty<float>();

    public SpectrumAnalyzer()
    {
        for (var i = 0; i < FftSize; i++)
            _window[i] = (float)(0.5 - 0.5 * Math.Cos(2 * Math.PI * i / (FftSize - 1)));
    }

    public void Configure(double sampleRate)
    {
        _sampleRate = sampleRate;
        Array.Clear(_history);
        _position = 0;
    }

    public void Push(float[] interleaved, int frames)
    {
        lock (_sync)
        {
            for (var i = 0; i < frames; i++)
            {
                var mono = (interleaved[i * 2] + interleaved[i * 2 + 1]) * 0.5f;
                _history[_position] = mono;
                _position = (_position + 1) & (FftSize - 1);
            }
        }
    }

    public float[] Compute(int bars, float attack = 0.55f, float release = 0.12f)
    {
        lock (_sync)
        {
            return ComputeCore(bars, attack, release);
        }
    }

    private float[] ComputeCore(int bars, float attack, float release)
    {
        if (_smoothed.Length != bars) _smoothed = new float[bars];

        var start = _position;
        for (var i = 0; i < FftSize; i++)
        {
            var sample = _history[(start + i) & (FftSize - 1)] * _window[i];
            _complex[i].X = sample;
            _complex[i].Y = 0;
        }

        FastFourierTransform.FFT(true, FftLog, _complex);

        var half = FftSize / 2;
        for (var i = 0; i < half; i++)
        {
            var re = _complex[i].X;
            var im = _complex[i].Y;
            _mags[i] = (float)Math.Sqrt(re * re + im * im);
        }

        const double minFreq = 32;
        const double maxFreq = 18000;
        var nyquist = _sampleRate / 2.0;

        for (var b = 0; b < bars; b++)
        {
            var f0 = minFreq * Math.Pow(maxFreq / minFreq, (double)b / bars);
            var f1 = minFreq * Math.Pow(maxFreq / minFreq, (double)(b + 1) / bars);
            var bin0 = Math.Clamp((int)(f0 / nyquist * half), 1, half - 2);
            var bin1 = Math.Clamp((int)(f1 / nyquist * half), bin0 + 1, half - 1);

            var peak = 0f;
            for (var bin = bin0; bin <= bin1; bin++)
                peak = Math.Max(peak, _mags[bin]);

            var db = 20 * Math.Log10(peak + 1e-9);
            var level = (float)Math.Clamp((db + 78) / 72.0, 0, 1);
            level = (float)Math.Pow(level, 1.35);

            var prev = _smoothed[b];
            _smoothed[b] = level > prev
                ? prev + (level - prev) * attack
                : prev + (level - prev) * release;
        }

        return _smoothed;
    }
}
