using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text;
using System.Threading.Channels;

namespace Sorter;

public sealed class LineSorterX
{
    private const int IoBufferSize = 1 << 20;
    private static readonly Encoding Utf8 = new UTF8Encoding(false);

    private readonly int _chunkSizeLines;
    private readonly int _workers;
    private readonly int _channelCapacity;

    public LineSorterX(int chunkSizeLines = 2_000_000, int? workers = null)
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

            chunks = await CreateChunksAsync(inputPath, tempDir, ct);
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
                using var bw = new BinaryWriter(fs, Utf8, false);

                foreach (var l in chunk)
                {
                    bw.Write(l.Number);

                    var bytes = Utf8.GetBytes(l.Text);
                    bw.Write((short)bytes.Length);
                    bw.Write(bytes);
                }

                chunkFiles.Add(path);
            }
        }, ct)).ToArray();

        using var fsIn = new FileStream(inputPath, FileMode.Open, FileAccess.Read, FileShare.Read, IoBufferSize, FileOptions.SequentialScan);
        using var sr = new StreamReader(fsIn, Encoding.UTF8, false, IoBufferSize);

        while (true)
        {
            var chunk = new List<Line>(_chunkSizeLines);

            for (int i = 0; i < _chunkSizeLines; i++)
            {
                var line = sr.ReadLine();
                if (line == null) break;

                if (string.IsNullOrWhiteSpace(line))
                    continue;

                chunk.Add(Parse(line));
            }

            if (chunk.Count == 0)
                break;

            await channel.Writer.WriteAsync(chunk, ct);

            if (chunk.Count < _chunkSizeLines)
                break;
        }

        channel.Writer.Complete();
        await Task.WhenAll(workers);

        return chunkFiles.ToList();
    }

    // ---------------- PHASE 2 ----------------

    private void Merge(List<string> chunks, string outputPath, CancellationToken ct)
    {
        var pq = new PriorityQueue<Cursor, Cursor>(CursorComparer.Instance);
        var readers = new List<BinaryReader>(chunks.Count);

        try
        {
            foreach (var file in chunks)
            {
                var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read, IoBufferSize, FileOptions.SequentialScan);
                var br = new BinaryReader(fs, Utf8, false);

                readers.Add(br);

                var c = new Cursor(br);

                if (c.TryRead())
                    pq.Enqueue(c, c);
            }

            using var ofs = new FileStream(outputPath, FileMode.Create, FileAccess.Write, FileShare.None, IoBufferSize, FileOptions.SequentialScan);
            using var sw = new StreamWriter(ofs, Utf8, IoBufferSize) { NewLine = "\n" };

            while (pq.Count > 0)
            {
                var c = pq.Dequeue();

                // convert ONLY at final output
                sw.Write(c.Number);
                sw.Write(". ");
                sw.Write(Utf8.GetString(c.Buffer, 0, c.Length));
                sw.Write('\n');

                if (c.TryRead())
                    pq.Enqueue(c, c);
            }
        }
        finally
        {
            foreach (var r in readers)
                r.Dispose();
        }
    }

    // ---------------- SUPPORT ----------------

    private static Line Parse(string line)
    {
        ReadOnlySpan<char> span = line.AsSpan();

        int dot = span.IndexOf('.');
        if (dot <= 0)
            throw new FormatException();

        int number = ParseInt(span[..dot]);

        int start = dot + 1;
        if (start < span.Length && span[start] == ' ')
            start++;

        return new Line(number, span[start..].ToString());
    }

    private static int ParseInt(ReadOnlySpan<char> s)
    {
        int v = 0;
        foreach (var c in s)
            v = v * 10 + (c - '0');
        return v;
    }
}

// ---------------- HARDCORE CURSOR ----------------

internal sealed class Cursor
{
    public int Number;
    public byte[] Buffer = new byte[256]; // reused
    public int Length;

    private readonly BinaryReader _reader;

    public Cursor(BinaryReader reader)
    {
        _reader = reader;
    }

    public bool TryRead()
    {
        try
        {
            Number = _reader.ReadInt32();
            int len = _reader.ReadInt16();

            if (Buffer.Length < len)
                Buffer = new byte[len];

            var read = _reader.Read(Buffer, 0, len);
            if (read != len) return false;

            Length = len;
            return true;
        }
        catch (EndOfStreamException)
        {
            return false;
        }
    }
}

// ---------------- BYTE COMPARER ----------------

sealed class CursorComparer : IComparer<Cursor>
{
    public static readonly CursorComparer Instance = new();

    public int Compare(Cursor? x, Cursor? y)
    {
        Debug.Assert(x is not null && y is not null);

        int len = Math.Min(x.Length, y.Length);

        for (int i = 0; i < len; i++)
        {
            int diff = x.Buffer[i] - y.Buffer[i];
            if (diff != 0) return diff;
        }

        int cmp = x.Length - y.Length;
        return cmp != 0 ? cmp : x.Number - y.Number;
    }
}