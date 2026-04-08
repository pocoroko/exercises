using static Generator.GeneratorCore;

namespace Generator;

internal static class FileGenerator
{
    public static void Generate(Options options, CancellationToken ct = default)
    {
        const int bufferSize = 1024 * 1024;

        using var fs = new FileStream(
            options.OutputPath,
            FileMode.Create,
            FileAccess.Write,
            FileShare.None,
            bufferSize,
            FileOptions.SequentialScan);

        var buffer = new byte[bufferSize];
        var rng = new FastRng((ulong)Environment.TickCount64);

        long written = 0;

        using var pool = new DupPool(options.DupPoolSize, options.DupRate);

        while (written < options.TargetSizeBytes)
        {
            if (ct.IsCancellationRequested)
                ct.ThrowIfCancellationRequested();

            int remainingTotal = (int)Math.Min(buffer.Length, options.TargetSizeBytes - written);

            int produced = FillBuffer(
                buffer.AsSpan(0, remainingTotal),
                ref rng,
                pool,
                options);

            fs.Write(buffer, 0, produced);
            written += produced;
        }
    }
}