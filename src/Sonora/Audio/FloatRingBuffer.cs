namespace Sonora.Audio;

/// <summary>Single-producer / single-consumer float ring buffer.</summary>
public sealed class FloatRingBuffer
{
    private readonly float[] _data;
    private readonly int _mask;
    private long _write;
    private long _read;
    private long _dropped;

    public FloatRingBuffer(int capacityFloats)
    {
        var cap = 1;
        while (cap < capacityFloats) cap <<= 1;
        _data = new float[cap];
        _mask = cap - 1;
    }

    public int Capacity => _data.Length;
    public int Available => (int)Math.Min(int.MaxValue, Volatile.Read(ref _write) - Volatile.Read(ref _read));
    public long Dropped => Interlocked.Read(ref _dropped);

    public void Write(ReadOnlySpan<float> source)
    {
        if (source.Length == 0) return;
        var available = Available;
        var free = _data.Length - available;
        if (source.Length > free)
        {
            Interlocked.Add(ref _dropped, source.Length - free);
            source = source[^free..];
        }

        var w = _write;
        for (var i = 0; i < source.Length; i++)
            _data[(int)((w + i) & _mask)] = source[i];
        Volatile.Write(ref _write, w + source.Length);
    }

    public int Read(Span<float> destination)
    {
        var available = Available;
        var count = Math.Min(available, destination.Length);
        var r = _read;
        for (var i = 0; i < count; i++)
            destination[i] = _data[(int)((r + i) & _mask)];
        Volatile.Write(ref _read, r + count);
        return count;
    }

    public void Drop(int count)
    {
        var available = Available;
        count = Math.Min(count, available);
        if (count <= 0) return;
        Volatile.Write(ref _read, _read + count);
    }

    public void Clear()
    {
        Volatile.Write(ref _read, Volatile.Read(ref _write));
    }
}
