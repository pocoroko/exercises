namespace Sorter;

internal readonly struct Line(int number, string text)
{
    public readonly int Number = number;
    public readonly string Text = text;
}

internal sealed class LineComparer : IComparer<Line>
{
    public static readonly IComparer<Line> Instance = new LineComparer();

    private LineComparer() { }

    public int Compare(Line x, Line y)
    {
        int cmp = string.CompareOrdinal(x.Text, y.Text);
        return cmp != 0 ? cmp : x.Number.CompareTo(y.Number);
    }
}

internal sealed class ChunkCursor(Line current, StreamReader reader)
{
    public Line Current = current;
    public StreamReader Reader = reader;
}

internal sealed class ChunkCursorComparer : IComparer<ChunkCursor>
{
    public static readonly ChunkCursorComparer Instance = new();

    private ChunkCursorComparer() { }

    public int Compare(ChunkCursor? x, ChunkCursor? y)
    {
        if (ReferenceEquals(x, y)) return 0;
        if (x is null) return -1;
        if (y is null) return 1;

        int cmp = string.CompareOrdinal(x.Current.Text, y.Current.Text);
        return cmp != 0
            ? cmp
            : x.Current.Number.CompareTo(y.Current.Number);
    }
}