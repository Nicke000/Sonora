using NAudio.Wave;

namespace Sonora.Audio;

/// <summary>
/// Pulls captured stereo float audio, applies a drift-tolerant 4-point Hermite
/// resampler, the 10-band EQ, and a limiter, then writes the output device format.
/// </summary>
public sealed class SonoraWaveProvider : IWaveProvider
{
    private static readonly Guid IeeeFloatSubFormat = new("00000003-0000-0010-8000-00aa00389b71");

    private readonly FloatRingBuffer _ring;
    private readonly WaveFormat _outFormat;
    private readonly int _inRate;
    private readonly int _outRate;
    private readonly int _outChannels;
    private readonly EqProcessor _eq;
    private readonly Limiter _limiter;
    private readonly SpectrumAnalyzer _spectrum;
    private readonly int _targetFrames;
    private readonly double _nominalRatio;
    private readonly float[] _stereo;
    private readonly float[] _frame = new float[2];
    private readonly byte[] _scratch = new byte[8];

    private float _l0, _l1, _l2, _l3;
    private float _r0, _r1, _r2, _r3;
    private double _phase;
    private bool _primed;
    private double _ratio;
    private float _peakL;
    private float _peakR;
    private long _underruns;
    private double _fillMs;

    public SonoraWaveProvider(FloatRingBuffer ring, int inputRate, WaveFormat outputFormat,
        EqProcessor eq, Limiter limiter, SpectrumAnalyzer spectrum, int targetMilliseconds)
    {
        _ring = ring;
        _inRate = inputRate;
        _outFormat = outputFormat;
        _outRate = outputFormat.SampleRate;
        _outChannels = outputFormat.Channels;
        _eq = eq;
        _limiter = limiter;
        _spectrum = spectrum;
        _targetFrames = Math.Max(256, targetMilliseconds * inputRate / 1000);
        _nominalRatio = (double)inputRate / outputFormat.SampleRate;
        _ratio = _nominalRatio;
        _stereo = new float[Math.Max(4096, outputFormat.SampleRate * 2)];
    }

    public WaveFormat WaveFormat => _outFormat;
    public float PeakL => _peakL;
    public float PeakR => _peakR;
    public long Underruns => Interlocked.Read(ref _underruns);
    public double FillMs => _fillMs;

    public int Read(byte[] buffer, int offset, int count)
    {
        var frames = count / _outFormat.BlockAlign;
        if (frames <= 0) return 0;

        if (_stereo.Length < frames * 2)
            return 0;

        var fillFrames = _ring.Available / 2;
        _fillMs = fillFrames * 1000.0 / _inRate;

        // Proportional drift control: speed up when the buffer is too full.
        var error = (fillFrames - _targetFrames) / (double)_targetFrames;
        _ratio = _nominalRatio * (1 + Math.Clamp(error * 0.0018, -0.0045, 0.0045));

        var localUnderrun = false;

        if (!_primed)
        {
            if (fillFrames >= Math.Max(48, _targetFrames / 2) && Prime())
            {
                _primed = true;
            }
            else
            {
                Array.Clear(_stereo, 0, frames * 2);
                WriteOutput(buffer, offset, frames);
                return frames * _outFormat.BlockAlign;
            }
        }

        for (var i = 0; i < frames; i++)
        {
            if (!_primed)
            {
                _stereo[i * 2] = 0;
                _stereo[i * 2 + 1] = 0;
                continue;
            }

            var t = (float)_phase;
            var t2 = t * t;
            var t3 = t2 * t;

            var l = 0.5f * (2 * _l1 + (-_l0 + _l2) * t + (2 * _l0 - 5 * _l1 + 4 * _l2 - _l3) * t2 + (-_l0 + 3 * _l1 - 3 * _l2 + _l3) * t3);
            var r = 0.5f * (2 * _r1 + (-_r0 + _r2) * t + (2 * _r0 - 5 * _r1 + 4 * _r2 - _r3) * t2 + (-_r0 + 3 * _r1 - 3 * _r2 + _r3) * t3);

            _stereo[i * 2] = l;
            _stereo[i * 2 + 1] = r;

            _phase += _ratio;
            while (_phase >= 1.0)
            {
                _phase -= 1.0;
                if (!Shift())
                {
                    _primed = false;
                    localUnderrun = true;
                    break;
                }
            }

            if (!_primed) continue;
        }

        if (localUnderrun) Interlocked.Increment(ref _underruns);

        _eq.BeginBlock();
        _eq.Process(_stereo, frames);
        _limiter.Process(_stereo, frames);

        // Metering and spectrum on the final signal.
        var pl = 0f;
        var pr = 0f;
        for (var i = 0; i < frames; i++)
        {
            var al = Math.Abs(_stereo[i * 2]);
            var ar = Math.Abs(_stereo[i * 2 + 1]);
            if (al > pl) pl = al;
            if (ar > pr) pr = ar;
        }
        _peakL = Math.Max(pl, _peakL * 0.86f);
        _peakR = Math.Max(pr, _peakR * 0.86f);
        _spectrum.Push(_stereo, frames);

        WriteOutput(buffer, offset, frames);
        return frames * _outFormat.BlockAlign;
    }

    private bool Prime()
    {
        if (!ReadFrame(out var l0, out var r0)) return false;
        if (!ReadFrame(out var l1, out var r1)) return false;
        if (!ReadFrame(out var l2, out var r2)) return false;

        _l0 = _l1 = l0; _r0 = _r1 = r0;
        _l2 = l1; _r2 = r1;
        _l3 = l2; _r3 = r2;
        _phase = 0;
        return true;
    }

    private bool Shift()
    {
        if (!ReadFrame(out var l, out var r)) return false;
        _l0 = _l1; _l1 = _l2; _l2 = _l3; _l3 = l;
        _r0 = _r1; _r1 = _r2; _r2 = _r3; _r3 = r;
        return true;
    }

    private bool ReadFrame(out float l, out float r)
    {
        l = r = 0;
        if (_ring.Available < 2) return false;
        if (_ring.Read(_frame) < 2) return false;
        l = _frame[0];
        r = _frame[1];
        return true;
    }

    private void WriteOutput(byte[] buffer, int offset, int frames)
    {
        var isFloat = _outFormat.Encoding == WaveFormatEncoding.IeeeFloat ||
                      (_outFormat is WaveFormatExtensible ext && ext.SubFormat == IeeeFloatSubFormat);

        if (isFloat && _outChannels == 2)
        {
            Buffer.BlockCopy(_stereo, 0, buffer, offset, frames * 8);
            return;
        }

        var bytesPerSample = _outFormat.BitsPerSample / 8;
        var pos = offset;
        for (var i = 0; i < frames; i++)
        {
            var l = _stereo[i * 2];
            var r = _stereo[i * 2 + 1];
            for (var ch = 0; ch < _outChannels; ch++)
            {
                var v = ch switch
                {
                    0 => l,
                    1 => r,
                    _ => (l + r) * 0.5f
                };
                if (isFloat && bytesPerSample == 4)
                {
                    BitConverter.TryWriteBytes(_scratch, v);
                    buffer[pos++] = _scratch[0];
                    buffer[pos++] = _scratch[1];
                    buffer[pos++] = _scratch[2];
                    buffer[pos++] = _scratch[3];
                }
                else if (_outFormat.BitsPerSample == 16)
                {
                    var s = (short)Math.Clamp(v * 32767f, short.MinValue, short.MaxValue);
                    buffer[pos++] = (byte)(s & 0xFF);
                    buffer[pos++] = (byte)((s >> 8) & 0xFF);
                }
                else if (_outFormat.BitsPerSample == 24)
                {
                    var s = (int)Math.Clamp(v * 8388607f, -8388608, 8388607);
                    buffer[pos++] = (byte)(s & 0xFF);
                    buffer[pos++] = (byte)((s >> 8) & 0xFF);
                    buffer[pos++] = (byte)((s >> 16) & 0xFF);
                }
                else if (_outFormat.BitsPerSample == 32)
                {
                    var s = (int)Math.Clamp(v * 2147483647.0, int.MinValue, int.MaxValue);
                    buffer[pos++] = (byte)(s & 0xFF);
                    buffer[pos++] = (byte)((s >> 8) & 0xFF);
                    buffer[pos++] = (byte)((s >> 16) & 0xFF);
                    buffer[pos++] = (byte)((s >> 24) & 0xFF);
                }
            }
        }
    }
}
