using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text;
using System.Threading.Channels;

namespace Sorter;

public sealed class LineSorterBin
{
    private const int IoBufferSize = 1 << 20; // 1MB
    private static readonly Encoding Utf8 = new UTF8Encoding(false);

    private readonly int _chunkSizeLines;
    private readonly int _workers;
    private readonly int _channelCapacity;

    public LineSorterBin(int chunkSizeLines = 2_000_000, int? workers = null)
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

        var workers = Enumerable.Range(0, _workers).Select(_ => Task.Run(async () =>
        {
            await foreach (var chunk in channel.Reader.ReadAllAsync(ct))
            {
                chunk.Sort(LineComparer.Instance);

                var path = Path.Combine(tempDir, Guid.NewGuid().ToString("N") + ".bin");

                using var fs = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None, IoBufferSize, FileOptions.SequentialScan);
                using var bw = new BinaryWriter(fs, Utf8, leaveOpen: false);

                foreach (var l in chunk)
                {
                    ct.ThrowIfCancellationRequested();

                    bw.Write(l.Number);

                    int byteCount = Utf8.GetByteCount(l.Text);
                    bw.Write((short)byteCount);

                    bw.Write(Utf8.GetBytes(l.Text));
                }

                chunkFiles.Add(path);
            }
        }, ct)).ToArray();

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
        var pq = new PriorityQueue<ChunkCursorBin, ChunkCursorBin>(ChunkCursorBinComparer.Instance);
        var readers = new List<BinaryReader>(chunks.Count);

        try
        {
            foreach (var file in chunks)
            {
                var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read, IoBufferSize, FileOptions.SequentialScan);
                var br = new BinaryReader(fs, Utf8, leaveOpen: false);

                readers.Add(br);

                var cursor = new ChunkCursorBin { Reader = br };

                if (TryRead(br, cursor))
                    pq.Enqueue(cursor, cursor);
            }

            using var ofs = new FileStream(outputPath, FileMode.Create, FileAccess.Write, FileShare.None, IoBufferSize, FileOptions.SequentialScan);
            using var sw = CreateWriter(ofs);

            while (pq.Count > 0)
            {
                ct.ThrowIfCancellationRequested();

                var item = pq.Dequeue();

                sw.Write(item.Number);
                sw.Write(". ");
                sw.WriteLine(item.Text);

                if (TryRead(item.Reader, item))
                    pq.Enqueue(item, item);
            }
        }
        finally
        {
            foreach (var r in readers)
                r.Dispose();
        }
    }

    // ---------------- SUPPORT ----------------

    private static bool TryRead(BinaryReader br, ChunkCursorBin c)
    {
        try
        {
            c.Number = br.ReadInt32();
            int len = br.ReadInt16();

            var bytes = br.ReadBytes(len);
            c.Text = Utf8.GetString(bytes);

            return true;
        }
        catch (EndOfStreamException)
        {
            return false;
        }
    }

    private static StreamWriter CreateWriter(Stream stream)
    {
        return new StreamWriter(stream, Utf8, IoBufferSize)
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

    private static int ParseInt(ReadOnlySpan<char> s)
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

// ---------------- MODELS ----------------


internal sealed class ChunkCursorBin
{
    public int Number;
    public string Text = null!;
    public BinaryReader Reader = null!;
}

sealed class ChunkCursorBinComparer : IComparer<ChunkCursorBin>
{
    public static readonly ChunkCursorBinComparer Instance = new();

    public int Compare(ChunkCursorBin? x, ChunkCursorBin? y)
    {
        int cmp = string.CompareOrdinal(x!.Text, y!.Text);
        return cmp != 0 ? cmp : x.Number - y.Number;
    }
}