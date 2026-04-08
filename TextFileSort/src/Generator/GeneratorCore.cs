using System.Buffers.Text;
using System.Runtime.CompilerServices;

namespace Generator;

internal static class GeneratorCore
{
    public static int FillBuffer(
        Span<byte> buffer,
        ref FastRng rng,
        DupPool pool,
        Options o)
    {
        int pos = 0;

        while (pos < buffer.Length)
        {
            int written = WriteLine(buffer.Slice(pos), ref rng, pool, o);

            if (written <= 0)
                break;

            pos += written;
        }
        
        // tail when no space for minimal valid line
        if (pos < buffer.Length)
        {
            return WriteTail(buffer, pos);
        }

        return pos;
    }


    // ================= LINE =================

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int WriteLine(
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

    private static int WriteTail(Span<byte> buffer, int pos)
    {
        // just fill remaining bytes
        buffer[pos..].Fill((byte)'\n');
        return buffer.Length;
    }

    // ================= RNG =================

    public struct FastRng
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
