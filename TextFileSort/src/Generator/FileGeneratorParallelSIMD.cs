using System.Buffers.Text;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace Generator;

internal static class FileGeneratorParallelSIMD
{
    private const int BufferSize = 1 * 1024 * 1024;
    private const int MinLineSize = 6;

    public static void Generate(Options o)
    {
        int threads = Environment.ProcessorCount;
        long total = o.TargetSizeBytes;
        long chunk = total / threads;

        Parallel.For(0, threads, i =>
        {
            long start = i * chunk;
            long end = (i == threads - 1) ? total : start + chunk;

            using var fs = new FileStream(
                o.OutputPath,
                FileMode.OpenOrCreate,
                FileAccess.Write,
                FileShare.Write,
                BufferSize,
                FileOptions.RandomAccess);

            WriteChunk(fs, start, end, o);
        });
    }

    private static void WriteChunk(FileStream fs, long start, long end, Options o)
    {
        var buffer = new byte[BufferSize];
        var rng = new FastRng((ulong)(start + 1));
        using var pool = new DupPool(o.DupPoolSize, o.DupRate);

        long written = start;
        fs.Position = start;

        while (written < end)
        {
            int pos = 0;

            while (pos < buffer.Length && written < end)
            {
                int remaining = (int)Math.Min(buffer.Length - pos, end - written);

                if (remaining < MinLineSize)
                    break;

                int line = WriteLine(buffer.AsSpan(pos, remaining), ref rng, pool, o);

                if (line <= 0 || line > remaining)
                    break;

                pos += line;
                written += line;
            }

            // no-progress fallback (critical)
            if (pos == 0)
            {
                int rem = (int)Math.Min(buffer.Length, end - written);
                buffer.AsSpan(0, rem).Fill((byte)'\n');
                pos = rem;
                written += rem;
            }

            fs.Write(buffer.AsSpan(0, pos));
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

        if (!Utf8Formatter.TryFormat(number, span.Slice(pos), out int w))
            return 0;

        pos += w;

        if (pos + 2 >= span.Length) return 0;
        span[pos++] = (byte)'.';
        span[pos++] = (byte)' ';

        int strStart = pos;
        int max = span.Length - pos - 1;
        if (max <= 0) return 0;

        if (pool.TryGet(out var dup))
        {
            if (dup.Length > max) return 0;
            dup.CopyTo(span.Slice(pos));
            pos += dup.Length;
        }
        else
        {
            int target = rng.NextRange(o.MinStringLength, o.MaxStringLength);
            if (target > max) target = max;

            int written = 0;
            bool first = true;

            while (written < target)
            {
                if (!first)
                {
                    if (written + 1 > target) break;
                    span[pos++] = (byte)' ';
                    written++;
                }

                int wordLen = Math.Min(target - written, 8); // SIMD chunk

                WriteWordSimd(span.Slice(pos, wordLen), ref rng, first);

                pos += wordLen;
                written += wordLen;
                first = false;
            }

            if (written == 0) return 0;

            pool.Add(span.Slice(strStart, written));
        }

        if (pos >= span.Length) return 0;
        span[pos++] = (byte)'\n';

        return pos;
    }

    // ================= SIMD WORD =================

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void WriteWordSimd(Span<byte> dst, ref FastRng rng, bool capitalize)
    {
        int len = dst.Length;

        if (Vector.IsHardwareAccelerated && len >= Vector<byte>.Count)
        {
            var vec = new Vector<byte>((byte)'a');

            Span<byte> tmp = stackalloc byte[Vector<byte>.Count];
            for (int i = 0; i < tmp.Length; i++)
                tmp[i] = (byte)(rng.Next() % 26);

            var rnd = new Vector<byte>(tmp);
            var result = vec + rnd;

            result.CopyTo(dst);

            if (capitalize && len > 0)
                dst[0] = (byte)(dst[0] - 32);
        }
        else
        {
            for (int i = 0; i < len; i++)
            {
                byte c = (byte)('a' + (rng.Next() % 26));
                if (capitalize && i == 0)
                    c = (byte)(c - 32);

                dst[i] = c;
            }
        }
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
    }
}