using System.IO.MemoryMappedFiles;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Generator;

internal static class FileGeneratorParallelCrazy
{
    private const int BufferSize = 1 * 1024 * 1024;
    private const int MinLineSize = 6;

    private static readonly byte[][] Words = BuildWords();
    private static readonly byte[][] LinePool = BuildLinePool();

    public static void Generate(Options o, CancellationToken ct = default)
    {
        long total = o.TargetSizeBytes;

        try
        {
            using var mmf = MemoryMappedFile.CreateFromFile(
                o.OutputPath,
                FileMode.Create,
                null,
                total);

            if (OperatingSystem.IsWindows())
                RunNuma(mmf, total, o, ct);
            else
                RunSimple(mmf, total, o, ct);
        }
        catch (Exception ex)
        {
            throw new IOException($"Generation failed: {ex.Message}", ex);
        }
    }

    // ================= EXECUTION =================

    private static void RunSimple(MemoryMappedFile mmf, long total, Options o, CancellationToken ct)
    {
        int threads = Environment.ProcessorCount;
        long chunk = total / threads;

        var workers = new Thread[threads];

        for (int i = 0; i < threads; i++)
        {
            int id = i;

            workers[i] = new Thread(() =>
            {
                long start = id * chunk;
                long end = (id == threads - 1) ? total : start + chunk;

                using var accessor = mmf.CreateViewAccessor(start, end - start);

                unsafe
                {
                    byte* ptr = null;
                    accessor.SafeMemoryMappedViewHandle.AcquirePointer(ref ptr);

                    try
                    {
                        WriteChunk(ptr + accessor.PointerOffset, end - start, o, (ulong)(start + 1), ct);
                    }
                    finally
                    {
                        accessor.SafeMemoryMappedViewHandle.ReleasePointer();
                    }
                }
            });

            workers[i].IsBackground = true;
            workers[i].Start();
        }

        foreach (var t in workers)
            t.Join();
    }

    private static void RunNuma(MemoryMappedFile mmf, long total, Options o, CancellationToken ct)
    {
        Numa.GetNumaHighestNodeNumber(out uint highestNode);
        int nodes = (int)highestNode + 1;

        long chunkPerNode = total / nodes;
        var threads = new Thread[nodes];

        for (int node = 0; node < nodes; node++)
        {
            int localNode = node;

            threads[node] = new Thread(() =>
            {
                if (Numa.GetNumaNodeProcessorMaskEx((ushort)localNode, out var affinity))
                {
                    Numa.SetThreadAffinityMask(Numa.GetCurrentThread(), affinity.Mask);
                }

                long start = localNode * chunkPerNode;
                long end = (localNode == nodes - 1) ? total : start + chunkPerNode;

                using var accessor = mmf.CreateViewAccessor(start, end - start);

                unsafe
                {
                    byte* ptr = null;
                    accessor.SafeMemoryMappedViewHandle.AcquirePointer(ref ptr);

                    try
                    {
                        WriteChunk(ptr + accessor.PointerOffset, end - start, o, (ulong)(start + 1), ct);
                    }
                    finally
                    {
                        accessor.SafeMemoryMappedViewHandle.ReleasePointer();
                    }
                }
            });

            threads[node].IsBackground = true;
            threads[node].Start();
        }

        foreach (var t in threads)
            t.Join();
    }

    // ================= CORE =================

    private static unsafe void WriteChunk(byte* dst, long length, Options o, ulong seed, CancellationToken ct)
    {
        var rng = new FastRng(seed);

        long written = 0;

        while (written < length)
        {
            ct.ThrowIfCancellationRequested();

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
                int space = remaining;

                if (space >= 5)
                {
                    byte* p = dst + written;
                    p[0] = (byte)'0';
                    p[1] = (byte)'.';
                    p[2] = (byte)' ';
                    p[3] = (byte)'A';
                    p[4] = (byte)'\n';
                    pos = 5;
                }
                else
                {
                    byte* p = dst + written;

                    if (space >= 1) p[0] = (byte)'0';
                    if (space >= 2) p[1] = (byte)'.';
                    if (space >= 3) p[2] = (byte)' ';
                    if (space >= 4) p[3] = (byte)'A';

                    pos = space;
                }
            }

            written += pos;
        }
    }

    // ================= LINE =================

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static unsafe int WriteLine(byte* dst, int max, ref FastRng rng, Options o)
    {
        if (max < MinLineSize)
            return 0;

        int pos = 0;

        int number = rng.NextRange(o.MinNumber, o.MaxNumber);
        pos += WriteInt(dst + pos, number);

        if (pos + 2 >= max) return 0;
        dst[pos++] = (byte)'.';
        dst[pos++] = (byte)' ';

        int maxStr = max - pos - 1;
        if (maxStr <= 0) return 0;

        if ((rng.Next() & 7) == 0)
        {
            var line = LinePool[rng.NextIndex(LinePool.Length)];
            if (line.Length <= maxStr)
            {
                fixed (byte* src = line)
                    Unsafe.CopyBlockUnaligned(dst + pos, src, (uint)line.Length);

                pos += line.Length;
                dst[pos++] = (byte)'\n';
                return pos;
            }
        }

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
                Unsafe.CopyBlockUnaligned(dst + pos, src, (uint)len);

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

    // ================= INT =================

    private static readonly byte[] DigitPairs = BuildDigitPairs();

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

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static unsafe int WriteInt(byte* dst, int value)
    {
        uint v = (uint)value;

        int pos = 10;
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

    // ================= DATA =================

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

    // ================= NUMA =================

    private static class Numa
    {
        [DllImport("kernel32.dll")]
        public static extern bool GetNumaHighestNodeNumber(out uint highestNodeNumber);

        [DllImport("kernel32.dll")]
        public static extern IntPtr GetCurrentThread();

        [DllImport("kernel32.dll")]
        public static extern UIntPtr SetThreadAffinityMask(IntPtr hThread, UIntPtr mask);

        [DllImport("kernel32.dll")]
        public static extern bool GetNumaNodeProcessorMaskEx(
            ushort node,
            out GROUP_AFFINITY affinity);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct GROUP_AFFINITY
    {
        public UIntPtr Mask;
        public ushort Group;
        public ushort Reserved1;
        public ushort Reserved2;
        public ushort Reserved3;
    }
}