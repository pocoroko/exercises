using System.Buffers;
using System.Threading.Channels;
using static Generator.GeneratorCore;

namespace Generator;

internal static class FileGeneratorAsync
{
    private static long seedCounter = DateTime.UtcNow.Ticks;

    public static async Task Generate(Options options, CancellationToken ct = default)
    {
        const int bufferSize = 1024 * 1024 * 4;

        using var fs = new FileStream(
            options.OutputPath,
            FileMode.Create,
            FileAccess.Write,
            FileShare.None,
            bufferSize,
            FileOptions.Asynchronous);

        var channel = Channel.CreateBounded<(byte[] Buffer, int Length)>(
            new BoundedChannelOptions(Environment.ProcessorCount * 2)
            {
                SingleReader = true,
                SingleWriter = false,
                FullMode = BoundedChannelFullMode.Wait
            });

        long remaining = options.TargetSizeBytes;

        var producers = Enumerable.Range(0, Math.Min(Environment.ProcessorCount, 4))
            .Select(_ => Task.Run(async () =>
            {
                var rng = new FastRng((ulong)Interlocked.Increment(ref seedCounter));
                using var pool = new DupPool(options.DupPoolSize, options.DupRate);

                while (!ct.IsCancellationRequested)
                {
                    int target;

                    while (true)
                    {
                        long current = Volatile.Read(ref remaining);
                        if (current <= 0)
                            return;

                        target = (int)Math.Min(bufferSize, current);

                        if (Interlocked.CompareExchange(ref remaining, current - target, current) == current)
                            break;
                    }

                    var buffer = ArrayPool<byte>.Shared.Rent(target);

                    try
                    {
                        int written = GeneratorCore.FillBuffer(buffer.AsSpan(0, target), ref rng, pool, options);

                        if (written <= 0)
                            continue;

                        await channel.Writer.WriteAsync((buffer, written), ct);
                        buffer = null!;
                    }
                    finally
                    {
                        if (buffer != null)
                            ArrayPool<byte>.Shared.Return(buffer);
                    }
                }
            }, ct))
            .ToArray();

        var consumer = Task.Run(async () =>
        {
            await foreach (var (buffer, length) in channel.Reader.ReadAllAsync(ct))
            {
                await fs.WriteAsync(buffer.AsMemory(0, length), ct);
                ArrayPool<byte>.Shared.Return(buffer);
            }
        }, ct);

        try
        {
            await Task.WhenAll(producers);
            channel.Writer.TryComplete();
        }
        catch (Exception ex)
        {
            channel.Writer.TryComplete(ex);
            throw;
        }

        await consumer;
    }
}