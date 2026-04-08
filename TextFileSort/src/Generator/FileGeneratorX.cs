using System.Buffers.Text;
using System.Runtime.CompilerServices;

namespace Generator;

internal static class FileGeneratorX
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
                int remainingGlobal = (int)Math.Min(
                    (long)(buffer.Length - pos),
                    o.TargetSizeBytes - written);

                if (remainingGlobal <= 0)
                    break;

                // if cannot fit minimal valid line → tail
                if (remainingGlobal < MinLineSize)
                    break;

                int line = WriteLine(
                    buffer.AsSpan(pos, remainingGlobal),
                    ref rng,
                    pool,
                    o);

                if (line == 0)
                    break;

                // exact size guarantee
                if (line > remainingGlobal)
                    line = remainingGlobal;

                pos += line;
                written += line;
            }

            // tail ONLY when no space for minimal valid line
            if (pos == 0)
            {
                int remaining = (int)(o.TargetSizeBytes - written);
                if (remaining <= 0)
                    break;

                int tail = WriteTail(buffer, remaining);

                pos = tail;
                written += tail;
            }

            fs.Write(buffer, 0, pos);
        }
    }

    // ================= LINE =================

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
        int max = span.Length - pos - 1; // reserve '\n'
        if (max <= 0) return 0;

        // ===== DUPLICATE (string only) =====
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
                    byte c = (byte)('a' + rng.Next26());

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

    // ================= TAIL =================

    private static int WriteTail(byte[] buffer, int remaining)
    {
        // just fill remaining bytes (no fake lines)
        buffer.AsSpan(0, remaining).Fill((byte)'\n');
        return remaining;
    }

    // ================= RNG =================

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

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public int Next26()
        {
            return (int)(((ulong)Next() * 26) >> 32);
        }
    }
}