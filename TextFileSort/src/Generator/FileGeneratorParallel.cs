using static Generator.GeneratorCore;

namespace Generator;

internal static class FileGeneratorParallel
{
    private const int BufferSize = 1 * 1024 * 1024;

    public static void Generate(Options o, CancellationToken ct = default)
    {
        int threads = Environment.ProcessorCount;
        long total = o.TargetSizeBytes;
        long chunk = total / threads;

        Parallel.For(0, threads, new ParallelOptions { CancellationToken = ct }, i =>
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

            WriteChunk(fs, start, end, o, ct);
        });
    }

    private static void WriteChunk(FileStream fs, long start, long end, Options o, CancellationToken ct)
    {
        var buffer = new byte[BufferSize];
        var rng = new FastRng((ulong)(start + 1));
        using var pool = new DupPool(o.DupPoolSize, o.DupRate);

        long written = start;
        fs.Position = start;

        while (written < end)
        {
            if (ct.IsCancellationRequested)
                ct.ThrowIfCancellationRequested();

            int target = (int)Math.Min(buffer.Length, end - written);

            int produced = FillBuffer(
                buffer.AsSpan(0, target),
                ref rng,
                pool,
                o);

            fs.Write(buffer, 0, produced);
            written += produced;
        }
    }
}