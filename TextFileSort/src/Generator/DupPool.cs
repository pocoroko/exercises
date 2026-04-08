using System.Buffers;

namespace Generator;

internal sealed class DupPool(int size, double rate, int maxItemSize = 1024) : IDisposable
{
    private readonly byte[][] _items = new byte[size][];
    private readonly int[] _lengths = new int[size];
    private readonly double _rate = rate;
    private readonly int _maxItemSize = maxItemSize;

    private int _count;
    private int _index;

    [ThreadStatic]
    private static Random? _rand;

    private static Random Rand =>
        _rand ??= new Random(unchecked(Environment.TickCount * 31 + Environment.CurrentManagedThreadId));

    public bool TryGet(out ReadOnlySpan<byte> value)
    {
        if (_count == 0 || Rand.NextDouble() > _rate)
        {
            value = default;
            return false;
        }

        int i = Rand.Next(_count);
        value = _items[i].AsSpan(0, _lengths[i]);
        return true;
    }

    public void Add(ReadOnlySpan<byte> data)
    {
        if (data.Length > _maxItemSize)
            return;

        var buffer = _items[_index];

        if (buffer == null || buffer.Length < data.Length)
        {
            if (buffer != null)
                ArrayPool<byte>.Shared.Return(buffer);

            buffer = ArrayPool<byte>.Shared.Rent(data.Length);
            _items[_index] = buffer;
        }

        data.CopyTo(buffer);
        _lengths[_index] = data.Length;

        if (_count < _items.Length)
            _count++;

        _index++;
        if (_index == _items.Length)
            _index = 0;
    }

    public void Dispose()
    {
        for (int i = 0; i < _items.Length; i++)
        {
            var b = _items[i];
            if (b != null)
            {
                ArrayPool<byte>.Shared.Return(b);
                _items[i] = null!;
            }
        }
    }
}