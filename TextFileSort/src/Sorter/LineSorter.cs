using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text;
using System.Threading.Channels;

namespace Sorter;

public sealed class LineSorter
{
    private const int IoBufferSize = 1 << 20; // 1MB

    private readonly int _chunkSizeLines;
    private readonly int _workers;
    private readonly int _channelCapacity;

    public LineSorter(int chunkSizeLines = 2_000_000, int? workers = null)
    {
        _chunkSizeLines = chunkSizeLines;
        _workers = workers ?? Environment.ProcessorCount;
        _channelCapacity = _workers * 2;
    }

    public async Task<SortMetrics> SortAsync(
        string inputPath,
        string outputPath,
        string? tempDir = null,
        CancellationToken ct = default)
    {
        var metrics = new SortMetrics();
        var total = Stopwatch.StartNew();

        List<string>? chunks = null;
        bool ownsTempDir = tempDir is null;

        tempDir ??= Path.Combine(Path.GetTempPath(), "filesorter_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);

        try
        {
            var sw = Stopwatch.StartNew();

            chunks = await CreateChunksAsync(inputPath, tempDir, ct).ConfigureAwait(false);
            metrics.Chunking = sw.Elapsed;

            sw.Restart();

            Merge(chunks, outputPath, ct);
            metrics.Merge = sw.Elapsed;
        }
        finally
        {
            total.Stop();
            metrics.Total = total.Elapsed;

            if (chunks != null)
            {
                foreach (var f in chunks)
                {
                    try { File.Delete(f); } catch { }
                }
            }

            if (ownsTempDir && Directory.Exists(tempDir))
            {
                try { Directory.Delete(tempDir, true); } catch { }
            }
        }

        return metrics;
    }

    // ---------------- PHASE 1 ----------------

    private async Task<List<string>> CreateChunksAsync(string inputPath, string tempDir, CancellationToken ct)
    {
        var channel = Channel.CreateBounded<List<Line>>(new BoundedChannelOptions(_channelCapacity)
        {
            FullMode = BoundedChannelFullMode.Wait,
            SingleWriter = true
        });

        var chunkFiles = new ConcurrentBag<string>();

        // workers
        var workers = Enumerable.Range(0, _workers).Select(_ => Task.Run(async () =>
        {
            await foreach (var chunk in channel.Reader.ReadAllAsync(ct))
            {
                chunk.Sort(LineComparer.Instance);

                var path = Path.Combine(tempDir, Guid.NewGuid().ToString("N") + ".txt");

                using var fs = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None, IoBufferSize, FileOptions.SequentialScan);
                using var sw = CreateWriter(fs);

                foreach (var l in chunk)
                {
                    ct.ThrowIfCancellationRequested();

                    sw.Write(l.Number);
                    sw.Write(". ");
                    sw.WriteLine(l.Text);
                }

                chunkFiles.Add(path);
            }
        }, ct)).ToArray();

        // producer (sync read = faster)
        using var fsIn = new FileStream(inputPath, FileMode.Open, FileAccess.Read, FileShare.Read, IoBufferSize, FileOptions.SequentialScan);
        using var sr = new StreamReader(fsIn, Encoding.UTF8, false, IoBufferSize);

        long lineNumber = 0;

        while (true)
        {
            ct.ThrowIfCancellationRequested();

            var chunk = new List<Line>(_chunkSizeLines);

            for (int i = 0; i < _chunkSizeLines; i++)
            {
                var line = sr.ReadLine();
                if (line == null) break;

                lineNumber++;

                if (string.IsNullOrWhiteSpace(line))
                    continue;

                try
                {
                    chunk.Add(Parse(line));
                }
                catch (Exception ex)
                {
                    var preview = line.Length > 100 ? line[..100] + "..." : line;
                    throw new FormatException($"Invalid line at #{lineNumber}: '{preview}'", ex);
                }
            }

            if (chunk.Count == 0)
                break;

            await channel.Writer.WriteAsync(chunk, ct).ConfigureAwait(false);

            if (chunk.Count < _chunkSizeLines)
                break;
        }

        channel.Writer.Complete();
        await Task.WhenAll(workers).ConfigureAwait(false);

        return chunkFiles.ToList();
    }

    // ---------------- PHASE 2 ----------------

    private void Merge(List<string> chunks, string outputPath, CancellationToken ct)
    {
        var pq = new PriorityQueue<ChunkCursor, ChunkCursor>(ChunkCursorComparer.Instance);
        var readers = new List<StreamReader>(chunks.Count);

        try
        {
            foreach (var file in chunks)
            {
                var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read, IoBufferSize, FileOptions.SequentialScan);
                var sr = new StreamReader(fs, Encoding.UTF8, false, IoBufferSize);

                readers.Add(sr);

                string? line;
                do
                {
                    line = sr.ReadLine();
                }
                while (line != null && string.IsNullOrWhiteSpace(line));

                if (line == null) continue;

                var parsed = Parse(line);
                var cursor = new ChunkCursor(parsed, sr);

                pq.Enqueue(cursor, cursor);
            }

            using var ofs = new FileStream(outputPath, FileMode.Create, FileAccess.Write, FileShare.None, IoBufferSize, FileOptions.SequentialScan);
            using var sw = CreateWriter(ofs);

            while (pq.Count > 0)
            {
                ct.ThrowIfCancellationRequested();

                var item = pq.Dequeue();

                sw.Write(item.Current.Number);
                sw.Write(". ");
                sw.WriteLine(item.Current.Text);

                string? next;
                do
                {
                    next = item.Reader.ReadLine();
                }
                while (next != null && string.IsNullOrWhiteSpace(next));

                if (next != null)
                {
                    item.Current = Parse(next);
                    pq.Enqueue(item, item);
                }
            }
        }
        finally
        {
            foreach (var r in readers)
                r.Dispose();
        }
    }

    // ---------------- SUPPORT ----------------

    static StreamWriter CreateWriter(Stream stream)
    {
        return new StreamWriter(stream, new UTF8Encoding(false), IoBufferSize)
        {
            NewLine = "\n"
        };
    }

    private static Line Parse(string line)
    {
        ReadOnlySpan<char> span = line.AsSpan();

        int dot = span.IndexOf('.');
        if (dot <= 0)
            throw new FormatException("Missing '.' separator");

        int number = ParseInt(span[..dot]);

        int textStart = dot + 1;
        if (textStart < span.Length && span[textStart] == ' ')
            textStart++;

        string text = span[textStart..].ToString();

        return new Line(number, text);
    }

    static int ParseInt(ReadOnlySpan<char> s)
    {
        int value = 0;
        foreach (var c in s)
        {
            if ((uint)(c - '0') > 9)
                throw new FormatException("Invalid number");

            value = value * 10 + (c - '0');
        }
        return value;
    }
}