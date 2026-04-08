namespace Sorter;

internal sealed class Options
{
    public string InputPath { get; }
    public string OutputPath { get; }
    public int ChunkSizeLines { get; }

    public Options(OptionsParams p)
    {
        ArgumentNullException.ThrowIfNull(p);

        ChunkSizeLines = p.ChunkSizeLines;
        OutputPath = p.OutputPath;
        InputPath = p.InputPath;
        
        Validate();
        EnsureOutputDirectory();
    }

    private void Validate()
    {
        if (string.IsNullOrWhiteSpace(InputPath))
            throw new ArgumentException("InputPath is required");

        if (!File.Exists(InputPath))
            throw new FileNotFoundException("Input file not found", InputPath);

        if (string.IsNullOrWhiteSpace(OutputPath))
            throw new ArgumentException("OutputPath is required");

        if (ChunkSizeLines <= 0)
            throw new ArgumentException("ChunkSizeLines must be > 0");
    }

    private void EnsureOutputDirectory()
    {
        var dir = Path.GetDirectoryName(OutputPath);

        if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            Directory.CreateDirectory(dir);
    }
}