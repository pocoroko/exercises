namespace Sorter;

public sealed class SortMetrics
{
    public TimeSpan Chunking { get; set; }
    public TimeSpan Merge { get; set; }
    public TimeSpan Total { get; set; }
}
