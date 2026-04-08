using System.Runtime.CompilerServices;

namespace Generator;

internal static class FileGeneratorXXX
{
    private const int BufferSize = 4 * 1024 * 1024;
    private const int MinLineSize = 12; // 9 digits + ". " + "\n"

    private static readonly byte[][] Words = BuildWords();
    private static readonly byte[] NumberPool = BuildNumberPool(); //  !!!

    public static unsafe void Generate(Options o)
    {
        using var fs = new FileStream(
            o.OutputPath,
            FileMode.Create,
            FileAccess.Write,
            FileShare.None,
            BufferSize,
            FileOptions.None);

        fs.SetLength(o.TargetSizeBytes);

        var buffer = new byte[BufferSize];
        var rng = new FastRng((ulong)Environment.TickCount64);
        using var pool = new DupPool(o.DupPoolSize, o.DupRate);

        long written = 0;

        fixed (byte* bufPtr = buffer)
        fixed (byte* numPtr = NumberPool)
        {
            while (written < o.TargetSizeBytes)
            {
                int pos = 0;

                while (pos < buffer.Length)
                {
                    int remaining = (int)Math.Min(
                        (long)(buffer.Length - pos),
                        o.TargetSizeBytes - written);

                    if (remaining < MinLineSize)
                        break;

                    int line = WriteLineUnsafe(
                        bufPtr + pos,
                        remaining,
                        numPtr,
                        ref rng,
                        pool,
                        o);

                    if (line <= 0 || line > remaining)
                        break;

                    pos += line;
                    written += line;
                }

                if (pos == 0)
                {
                    int rem = (int)(o.TargetSizeBytes - written);
                    buffer.AsSpan(0, rem).Fill((byte)'\n');
                    pos = rem;
                    written += rem;
                }

                fs.Write(buffer.AsSpan(0, pos));
            }
        }
    }

    // ================= LINE =================

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static unsafe int WriteLineUnsafe(
        byte* dst,
        int max,
        byte* numberPool,
        ref FastRng rng,
        DupPool pool,
        Options o)
    {
        int pos = 0;

        // ===== number (fixed 9 digits) =====
        int idx = rng.NextIndex(1_000_000); // 1M precomputed
        byte* src = numberPool + idx * 9;

        Unsafe.CopyBlockUnaligned(dst, src, 9);
        pos += 9;

        if (pos + 2 >= max) return 0;
        dst[pos++] = (byte)'.';
        dst[pos++] = (byte)' ';

        int strStart = pos;
        int limit = max - pos - 1;

        if (limit <= 0) return 0;

        if (pool.TryGet(out var dup))
        {
            if (dup.Length > limit)
                return 0;

            fixed (byte* d = dup)
            {
                Unsafe.CopyBlockUnaligned(dst + pos, d, (uint)dup.Length);
            }

            pos += dup.Length;
        }
        else
        {
            int target = rng.NextRange(o.MinStringLength, o.MaxStringLength);
            if (target > limit) target = limit;

            int written = 0;
            bool first = true;

            while (written < target)
            {
                if (!first)
                {
                    if (written + 1 > target) break;
                    dst[pos++] = (byte)' ';
                    written++;
                }

                var word = Words[rng.NextIndex(Words.Length)];
                int len = word.Length;

                if (written + len > target)
                    len = target - written;

                fixed (byte* w = word)
                {
                    Unsafe.CopyBlockUnaligned(dst + pos, w, (uint)len);
                }

                if (first && len > 0)
                    dst[pos] = (byte)(dst[pos] - 32);

                pos += len;
                written += len;
                first = false;
            }

            if (written == 0) return 0;

            pool.Add(new ReadOnlySpan<byte>(dst + strStart, written));
        }

        if (pos >= max) return 0;
        dst[pos++] = (byte)'\n';

        return pos;
    }

    // ================= NUMBER POOL =================

    private static byte[] BuildNumberPool()
    {
        var arr = new byte[1_000_000 * 9];

        for (int i = 0; i < 1_000_000; i++)
        {
            int v = i;
            int offset = i * 9;

            for (int d = 8; d >= 0; d--)
            {
                arr[offset + d] = (byte)('0' + (v % 10));
                v /= 10;
            }
        }

        return arr;
    }

    // ================= WORDS =================

    private static byte[][] BuildWords()
    {
        var rng = new FastRng(12345);
        var words = new byte[1024][];

        for (int i = 0; i < words.Length; i++)
        {
            int len = 3 + (int)(rng.Next() % 8);
            var w = new byte[len];

            for (int j = 0; j < len; j++)
                w[j] = (byte)('a' + (rng.Next() % 26));

            words[i] = w;
        }

        return words;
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

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public int NextRange(int min, int max)
        {
            uint range = (uint)(max - min + 1);
            return min + (int)(((ulong)Next() * range) >> 32);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public int NextIndex(int len)
        {
            return (int)(((ulong)Next() * (uint)len) >> 32);
        }
    }
}