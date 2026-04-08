using System.Buffers.Text;
using System.Runtime.CompilerServices;

namespace Generator;

internal static class FileGeneratorXX
{
    private const int BufferSize = 1 * 1024 * 1024;
    private const int MinLineSize = 6; // "0. A\n"

    public static void Generate(Options o)
    {
        using var fs = new FileStream(
            o.OutputPath,
            FileMode.Create,
            FileAccess.Write,
            FileShare.None,
            BufferSize,
            FileOptions.SequentialScan);

        var buffer = new byte[BufferSize];
        var rng = new FastRng((ulong)Environment.TickCount64);
        using var pool = new DupPool(o.DupPoolSize, o.DupRate);

        long written = 0;

        while (written < o.TargetSizeBytes)
        {
            int pos = 0;

            while (pos < buffer.Length)
            {
                int remaining = (int)Math.Min(
                    (long)(buffer.Length - pos),
                    o.TargetSizeBytes - written);

                if (remaining <= 0)
                    break;

                // if cannot fit minimal valid line → tail
                if (remaining < MinLineSize)
                    break;

                int line = WriteLine(
                    buffer.AsSpan(pos, remaining),
                    ref rng,
                    pool,
                    o);

                if (line == 0)
                    break;

                // exact size guarantee
                if (line > remaining)
                    line = remaining;

                pos += line;
                written += line;
            }

            // tail ONLY when no space for minimal valid line
            if (pos == 0)
            {
                int remaining = (int)(o.TargetSizeBytes - written);
                if (remaining <= 0)
                    break;

                buffer.AsSpan(0, remaining).Fill((byte)'\n');
                pos = remaining;
                written += remaining;
            }

            fs.Write(buffer, 0, pos);
        }
    }

    // ===== LINE

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int WriteLine(
        Span<byte> span,
        ref FastRng rng,
        DupPool pool,
        Options o)
    {
        int pos = 0;

        int number = rng.NextRange(o.MinNumber, o.MaxNumber);

        if (!Utf8Formatter.TryFormat(number, span, out int w))
            return 0;

        pos += w;

        if (pos + 2 >= span.Length) return 0;
        span[pos++] = (byte)'.';
        span[pos++] = (byte)' ';

        int strStart = pos;
        int max = span.Length - pos - 1;
        if (max <= 0) return 0;

        // ===== DUP string only
        if (pool.TryGet(out var dup))
        {
            if (dup.Length > max)
                return 0;

            dup.CopyTo(span.Slice(pos));
            pos += dup.Length;
        }
        else
        {
            int target = rng.NextRange(o.MinStringLength, o.MaxStringLength);
            if (target > max) target = max;

            int written = 0;
            bool firstWord = true;

            uint bits = 0;
            int bitCount = 0;

            while (written < target)
            {
                if (!firstWord)
                {
                    if (written + 1 > target) break;
                    span[pos++] = (byte)' ';
                    written++;
                }

                int wordLen = rng.NextRange(1, 10);
                if (written + wordLen > target)
                    wordLen = target - written;

                if (pos + wordLen > span.Length)
                    return 0;

                for (int i = 0; i < wordLen; i++)
                {
                    if (bitCount < 5)
                    {
                        bits = rng.Next();
                        bitCount = 32;
                    }

                    int v = (int)(bits & 31); // 0..31
                    bits >>= 5;
                    bitCount -= 5;

                    if (v >= 26) v -= 26;

                    byte c = (byte)('a' + v);

                    if (firstWord && i == 0)
                        c = (byte)(c - 32);

                    span[pos++] = c;
                }

                written += wordLen;
                firstWord = false;
            }

            if (written == 0) return 0;

            pool.Add(span.Slice(strStart, written));
        }

        if (pos >= span.Length) return 0;
        span[pos++] = (byte)'\n';

        return pos;
    }

    // ===== RNG

    private struct FastRng
    {
        private uint _state;

        public FastRng(ulong seed)
        {
            _state = (uint)seed;
            if (_state == 0) _state = 1;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public uint Next()
        {
            uint x = _state;
            x ^= x << 13;
            x ^= x >> 17;
            x ^= x << 5;
            _state = x;
            return x;
        }

        // no %
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public int NextRange(int min, int max)
        {
            uint range = (uint)(max - min + 1);
            return min + (int)(((ulong)Next() * range) >> 32);
        }
    }
}