namespace Sonora.Audio;

/// <summary>
/// RBJ peaking EQ biquad with per-block gain smoothing and stereo state.
/// </summary>
public sealed class Biquad
{
    private double _b0 = 1, _b1, _b2, _a1, _a2;
    private double _z1L, _z2L, _z1R, _z2R;

    public double Frequency { get; }
    public double Q { get; }
    public double CurrentGainDb { get; private set; }
    public double TargetGainDb { get; set; }
    public double SampleRate { get; private set; } = 48000;

    public Biquad(double frequency, double q)
    {
        Frequency = frequency;
        Q = q;
    }

    public void Reset(double sampleRate)
    {
        SampleRate = sampleRate;
        _z1L = _z2L = _z1R = _z2R = 0;
        Recalculate(CurrentGainDb);
    }

    public void UpdateForBlock(double sampleRate, double smoothing = 0.22)
    {
        SampleRate = sampleRate;
        var diff = TargetGainDb - CurrentGainDb;
        if (Math.Abs(diff) < 0.004)
        {
            CurrentGainDb = TargetGainDb;
        }
        else
        {
            CurrentGainDb += diff * smoothing;
        }
        Recalculate(CurrentGainDb);
    }

    private void Recalculate(double gainDb)
    {
        if (Math.Abs(gainDb) < 0.0005)
        {
            _b0 = 1; _b1 = 0; _b2 = 0; _a1 = 0; _a2 = 0;
            return;
        }

        var a = Math.Pow(10, gainDb / 40.0);
        var w0 = 2 * Math.PI * Frequency / SampleRate;
        var cosW = Math.Cos(w0);
        var alpha = Math.Sin(w0) / (2 * Q);

        var b0 = 1 + alpha * a;
        var b1 = -2 * cosW;
        var b2 = 1 - alpha * a;
        var a0 = 1 + alpha / a;
        var a1 = -2 * cosW;
        var a2 = 1 - alpha / a;

        _b0 = b0 / a0;
        _b1 = b1 / a0;
        _b2 = b2 / a0;
        _a1 = a1 / a0;
        _a2 = a2 / a0;
    }

    public float ProcessLeft(float x)
    {
        var y = _b0 * x + _z1L;
        _z1L = _b1 * x - _a1 * y + _z2L;
        _z2L = _b2 * x - _a2 * y;
        return (float)y;
    }

    public float ProcessRight(float x)
    {
        var y = _b0 * x + _z1R;
        _z1R = _b1 * x - _a1 * y + _z2R;
        _z2R = _b2 * x - _a2 * y;
        return (float)y;
    }

    public double MagnitudeDb(double frequency, double sampleRate)
    {
        var w = 2 * Math.PI * frequency / sampleRate;
        var cos1 = Math.Cos(w);
        var sin1 = Math.Sin(w);
        var cos2 = Math.Cos(2 * w);
        var sin2 = Math.Sin(2 * w);

        var numRe = _b0 + _b1 * cos1 + _b2 * cos2;
        var numIm = -_b1 * sin1 - _b2 * sin2;
        var denRe = 1 + _a1 * cos1 + _a2 * cos2;
        var denIm = -_a1 * sin1 - _a2 * sin2;

        var num = Math.Sqrt(numRe * numRe + numIm * numIm);
        var den = Math.Sqrt(denRe * denRe + denIm * denIm);
        if (den < 1e-12) return 0;
        return 20 * Math.Log10(num / den);
    }
}
