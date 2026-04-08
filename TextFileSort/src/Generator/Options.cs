namespace Generator;

internal enum GeneratorMode
{
    Sync,
    Parallel,
    Async
}

internal sealed record Options
{
    public string OutputPath { get; init; } = "output.txt";
    public long TargetSizeBytes { get; init; } = 100L * 1024 * 1024 * 1024;

    public int DupPoolSize { get; init; } = 1000;
    public double DupRate { get; init; } = 0.2;

    public int MinNumber { get; init; } = 0;
    public int MaxNumber { get; init; } = int.MaxValue;

    public int MinStringLength { get; init; } = 1;
    public int MaxStringLength { get; init; } = 128;

    public GeneratorMode Mode { get; init; } = GeneratorMode.Sync;

    public void Validate()
    {
        if (string.IsNullOrWhiteSpace(OutputPath))
            throw new ArgumentException("OutputPath is required");

        if (TargetSizeBytes <= 0)
            throw new ArgumentException("TargetSizeBytes must be > 0");

        if (DupPoolSize <= 0 || DupPoolSize > 1_000_000)
            throw new ArgumentException("DupPoolSize invalid");

        if (DupRate < 0 || DupRate > 1)
            throw new ArgumentOutOfRangeException(nameof(DupRate));

        if (MinNumber > MaxNumber)
            throw new ArgumentException("MinNumber > MaxNumber");

        if (MinStringLength <= 0 || MaxStringLength <= 0)
            throw new ArgumentException("String length must be > 0");

        if (MinStringLength > MaxStringLength)
            throw new ArgumentException("MinStringLength > MaxStringLength");

        if (MaxStringLength > 128)
            throw new ArgumentException("MaxStringLength must be <= 128");

        var dir = Path.GetDirectoryName(OutputPath);
        if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            Directory.CreateDirectory(dir);
    }
}