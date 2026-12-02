using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace Sonora.Audio;

public static class TonePlayer
{
    public static void Play(string deviceId, double frequency = 1000, double gain = 0.18, int durationMs = 2200)
    {
        var enumerator = new MMDeviceEnumerator();
        var device = enumerator.GetDevice(deviceId);
        var format = device.AudioClient.MixFormat;
        var provider = new ToneProvider(format, frequency, gain);
        var output = new WasapiOut(device, AudioClientShareMode.Shared, true, 60);
        output.Init(provider);
        output.Play();

        var timer = new System.Threading.Timer(_ =>
        {
            try { output.Stop(); } catch { }
            try { output.Dispose(); } catch { }
            try { device.Dispose(); } catch { }
            try { enumerator.Dispose(); } catch { }
        }, null, durationMs, System.Threading.Timeout.Infinite);
        GC.KeepAlive(timer);
    }

    private sealed class ToneProvider : IWaveProvider
    {
        private readonly WaveFormat _format;
        private readonly double _frequency;
        private readonly double _gain;
        private readonly int _bytesPerSample;
        private readonly float[] _frame;
        private long _position;

        public ToneProvider(WaveFormat format, double frequency, double gain)
        {
            _format = format;
            _frequency = frequency;
            _gain = gain;
            _bytesPerSample = format.BitsPerSample / 8;
            _frame = new float[format.Channels];
        }

        public WaveFormat WaveFormat => _format;

        public int Read(byte[] buffer, int offset, int count)
        {
            var frames = count / _format.BlockAlign;
            var pos = offset;
            for (var i = 0; i < frames; i++)
            {
                var value = (float)(Math.Sin(2 * Math.PI * _frequency * _position / _format.SampleRate) * _gain);
                _position++;
                for (var ch = 0; ch < _format.Channels; ch++)
                {
                    if (_format.Encoding == WaveFormatEncoding.IeeeFloat && _bytesPerSample == 4)
                    {
                        BitConverter.TryWriteBytes(new Span<byte>(buffer, pos, 4), value);
                        pos += 4;
                    }
                    else if (_format.BitsPerSample == 16)
                    {
                        var s = (short)(value * 32767);
                        buffer[pos++] = (byte)(s & 0xFF);
                        buffer[pos++] = (byte)((s >> 8) & 0xFF);
                    }
                    else if (_format.BitsPerSample == 24)
                    {
                        var s = (int)(value * 8388607);
                        buffer[pos++] = (byte)(s & 0xFF);
                        buffer[pos++] = (byte)((s >> 8) & 0xFF);
                        buffer[pos++] = (byte)((s >> 16) & 0xFF);
                    }
                    else
                    {
                        var s = (int)(value * 2147483647);
                        buffer[pos++] = (byte)(s & 0xFF);
                        buffer[pos++] = (byte)((s >> 8) & 0xFF);
                        buffer[pos++] = (byte)((s >> 16) & 0xFF);
                        buffer[pos++] = (byte)((s >> 24) & 0xFF);
                    }
                }
            }
            return frames * _format.BlockAlign;
        }
    }
}

