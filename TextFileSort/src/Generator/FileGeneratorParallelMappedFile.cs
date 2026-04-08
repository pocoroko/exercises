using System.IO.MemoryMappedFiles;
using System.Runtime.CompilerServices;

namespace Generator;

internal static class FileGeneratorParallelMappedFile
{
    private const int BufferSize = 1 * 1024 * 1024;
    private const int MinLineSize = 6;

    private static readonly byte[][] Words = BuildWords();
    private static readonly byte[][] LinePool = BuildLinePool();

    public static void Generate(Options o)
    {
        int threads = Environment.ProcessorCount;
        long total = o.TargetSizeBytes;
        long chunk = total / threads;

        using var mmf = MemoryMappedFile.CreateFromFile(
            o.OutputPath,
            FileMode.Create,
            null,
            total);

        Parallel.For(0, threads, i =>
        {
            long start = i * chunk;
            long end = (i == threads - 1) ? total : start + chunk;

            using var accessor = mmf.CreateViewAccessor(start, end - start);

            unsafe
            {
                byte* ptr = null;
                accessor.SafeMemoryMappedViewHandle.AcquirePointer(ref ptr);

                try
                {
                    WriteChunk(ptr + accessor.PointerOffset, end - start, o, (ulong)(start + 1));
                }
                finally
                {
                    accessor.SafeMemoryMappedViewHandle.ReleasePointer();
                }
            }
        });
    }

    private static unsafe void WriteChunk(byte* dst, long length, Options o, ulong seed)
    {
        var rng = new FastRng(seed);

        long written = 0;

        while (written < length)
        {
            int remaining = (int)Math.Min(BufferSize, length - written);

            int pos = 0;

            while (pos < remaining)
            {
                int space = remaining - pos;

                if (space < MinLineSize)
                    break;

                int line = WriteLine(dst + written + pos, space, ref rng, o);

                if (line <= 0 || line > space)
                    break;

                pos += line;
            }

            if (pos == 0)
            {
                int tail = remaining;
                Unsafe.InitBlockUnaligned(dst + written, (byte)'\n', (uint)tail);
                pos = tail;
            }

            written += pos;
        }
    }

    // ================= LINE =================

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static unsafe int WriteLine(byte* dst, int max, ref FastRng rng, Options o)
    {
        int pos = 0;

        // ===== ultra int (no formatter) =====
        int number = rng.NextRange(o.MinNumber, o.MaxNumber);
        pos += WriteInt(dst + pos, number);

        if (pos + 2 >= max) return 0;
        dst[pos++] = (byte)'.';
        dst[pos++] = (byte)' ';

        int maxStr = max - pos - 1;
        if (maxStr <= 0) return 0;

        // ===== line pool (fast path) =====
        if ((rng.Next() & 7) == 0) // ~12.5%
        {
            var line = LinePool[rng.NextIndex(LinePool.Length)];
            if (line.Length <= maxStr)
            {
                fixed (byte* src = line)
                {
                    Unsafe.CopyBlockUnaligned(dst + pos, src, (uint)line.Length);
                }
                pos += line.Length;

                dst[pos++] = (byte)'\n';
                return pos;
            }
        }

        // ===== build from words =====
        int target = rng.NextRange(o.MinStringLength, o.MaxStringLength);
        if (target > maxStr) target = maxStr;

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

            fixed (byte* src = word)
            {
                Unsafe.CopyBlockUnaligned(dst + pos, src, (uint)len);
            }

            if (first && len > 0)
                dst[pos] = (byte)(dst[pos] - 32);

            pos += len;
            written += len;
            first = false;
        }

        if (written == 0) return 0;

        dst[pos++] = (byte)'\n';
        return pos;
    }

    // ================= FAST INT =================
    private static byte[] BuildDigitPairs()
    {
        var table = new byte[200];

        for (int i = 0; i < 100; i++)
        {
            int idx = i * 2;
            table[idx] = (byte)('0' + (i / 10));
            table[idx + 1] = (byte)('0' + (i % 10));
        }

        return table;
    }

    private static readonly byte[] DigitPairs = BuildDigitPairs();


    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static unsafe int WriteInt(byte* dst, int value)
    {
        uint v = (uint)value;

        int pos = 10; // max int digits
        byte* p = dst + pos;

        while (v >= 100)
        {
            uint i = (v % 100) * 2;
            v /= 100;
            p -= 2;
            p[0] = DigitPairs[i];
            p[1] = DigitPairs[i + 1];
        }

        if (v < 10)
        {
            *--p = (byte)('0' + v);
        }
        else
        {
            uint i = v * 2;
            p -= 2;
            p[0] = DigitPairs[i];
            p[1] = DigitPairs[i + 1];
        }

        int len = (int)(dst + 10 - p);

        Buffer.MemoryCopy(p, dst, len, len);

        return len;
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

    private static byte[][] BuildLinePool()
    {
        var rng = new FastRng(54321);
        var lines = new byte[2048][];

        for (int i = 0; i < lines.Length; i++)
        {
            int len = 10 + (int)(rng.Next() % 40);
            var line = new byte[len];

            for (int j = 0; j < len; j++)
                line[j] = (byte)('a' + (rng.Next() % 26));

            lines[i] = line;
        }

        return lines;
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