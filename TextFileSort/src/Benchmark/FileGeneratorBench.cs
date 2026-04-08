using BenchmarkDotNet.Attributes;
using Generator;
using Options = Generator.Options;

namespace Benchmark;

[MemoryDiagnoser]
public class FileGeneratorBench
{
    private Options _options = null!;
    private string _filePath = null!;

    [Params(10_000_000/*, 100_000_000*/)] // 10MB, 100MB
    public long Size;

    [GlobalSetup]
    public void Setup()
    {
        _filePath = Path.Combine(Path.GetTempPath(), $"gen_{Guid.NewGuid()}.txt");

        _options = new Options
        {
            OutputPath = _filePath,
            TargetSizeBytes = Size,
            DupPoolSize = 1000,
            DupRate = 0.2,
            MinNumber = 0,
            MaxNumber = int.MaxValue,
            MinStringLength = 5,
            MaxStringLength = 64
        };

    }

    [Benchmark]
    public void GenerateFile()
        => FileGenerator.Generate(_options);

    [Benchmark]
    public Task GenerateFileAsync()
        => FileGeneratorAsync.Generate(_options);

    [Benchmark]
    public void GenerateFileParallel()
        => FileGeneratorParallel.Generate(_options);

    [Benchmark]
    public void GenerateFileParallelSIMD()
        => FileGeneratorParallelSIMD.Generate(_options);

    [Benchmark]
    public void GenerateFileParallelMappedFile()
        => FileGeneratorParallelMappedFile.Generate(_options);

    [Benchmark]
    public void GenerateFileParallelCrazy()
        => FileGeneratorParallelCrazy.Generate(_options);

    [Benchmark]
    public void GenerateFileX()
        => FileGeneratorX.Generate(_options);

    [Benchmark]
    public void GenerateFileXX()
        => FileGeneratorXX.Generate(_options);

    [Benchmark]
    public void GenerateFileXXX()
        => FileGeneratorXXX.Generate(_options);

    [GlobalCleanup]
    public void Cleanup()
    {
        if (File.Exists(_filePath))
            File.Delete(_filePath);
    }
}
