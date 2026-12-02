namespace Sonora.Audio;

public sealed class Limiter
{
    private double _envL;
    private double _envR;
    private readonly double _attack;
    private readonly double _release;
    private readonly double _threshold;

    public bool Enabled { get; set; } = true;

    public Limiter(double sampleRate, double threshold = 0.95)
    {
        _threshold = threshold;
        _attack = Math.Exp(-1.0 / (sampleRate * 0.0015));
        _release = Math.Exp(-1.0 / (sampleRate * 0.120));
    }

    public void Process(float[] buffer, int frames)
    {
        if (!Enabled) return;
        for (var i = 0; i < frames; i++)
        {
            var idx = i * 2;
            var l = buffer[idx];
            var r = buffer[idx + 1];

            _envL = NextEnv(_envL, Math.Abs(l));
            _envR = NextEnv(_envR, Math.Abs(r));

            var gl = _envL > _threshold ? _threshold / _envL : 1.0;
            var gr = _envR > _threshold ? _threshold / _envR : 1.0;

            l = (float)Math.Clamp(l * gl, -1.0, 1.0);
            r = (float)Math.Clamp(r * gr, -1.0, 1.0);

            buffer[idx] = l;
            buffer[idx + 1] = r;
        }
    }

    private double NextEnv(double env, double peak)
    {
        var coeff = peak > env ? _attack : _release;
        return coeff * env + (1 - coeff) * peak;
    }

    public void Reset()
    {
        _envL = _envR = 0;
    }
}
