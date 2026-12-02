using Sonora.Models;

namespace Sonora.Audio;

public sealed class EqProcessor
{
    private readonly Biquad[] _bands;
    private readonly object _sync = new();
    private double _sampleRate = 48000;
    private double _preampGain = 1;
    private double _preampTarget = 1;
    private double _masterGain = 1;
    private double _masterTarget = 1;

    public EqProcessor()
    {
        _bands = EqBandDefinition.All.Select(b => new Biquad(b.Frequency, b.Q)).ToArray();
    }

    public double SampleRate => _sampleRate;

    public void Configure(double sampleRate)
    {
        _sampleRate = sampleRate;
        foreach (var b in _bands) b.Reset(sampleRate);
    }

    public void SetTargets(IReadOnlyList<double> gains, double preampDb, double masterDb)
    {
        lock (_sync)
        {
            for (var i = 0; i < _bands.Length && i < gains.Count; i++)
                _bands[i].TargetGainDb = gains[i];
            _preampTarget = DbToLinear(preampDb);
            _masterTarget = DbToLinear(masterDb);
        }
    }

    public void SetBypass(bool bypass)
    {
        lock (_sync)
        {
            if (bypass)
            {
                foreach (var b in _bands) b.TargetGainDb = 0;
                _preampTarget = 1;
            }
        }
    }

    public void BeginBlock()
    {
        lock (_sync)
        {
            foreach (var b in _bands) b.UpdateForBlock(_sampleRate);
            _preampGain += (_preampTarget - _preampGain) * 0.25;
            _masterGain += (_masterTarget - _masterGain) * 0.25;
        }
    }

    /// <summary>Processes interleaved stereo float samples in place.</summary>
    public void Process(float[] buffer, int frames)
    {
        var preamp = (float)(_preampGain * _masterGain);
        for (var i = 0; i < frames; i++)
        {
            var idx = i * 2;
            var l = buffer[idx] * preamp;
            var r = buffer[idx + 1] * preamp;
            foreach (var b in _bands)
            {
                l = b.ProcessLeft(l);
                r = b.ProcessRight(r);
            }
            buffer[idx] = l;
            buffer[idx + 1] = r;
        }
    }

    public double MagnitudeDb(double frequency)
    {
        var db = 20 * Math.Log10(Math.Max(1e-9, _preampGain * _masterGain));
        foreach (var b in _bands) db += b.MagnitudeDb(frequency, _sampleRate);
        return db;
    }

    public void Reset()
    {
        foreach (var b in _bands) b.Reset(_sampleRate);
        _preampGain = _preampTarget;
        _masterGain = _masterTarget;
    }

    private static double DbToLinear(double db) => Math.Pow(10, db / 20.0);
}
