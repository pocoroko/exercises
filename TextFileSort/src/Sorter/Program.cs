namespace Sorter;

internal class Program
{
    static async Task<int> Main(string[] args)
    {
        using var cts = new CancellationTokenSource();

        void handler(object? _, ConsoleCancelEventArgs e)
        {
            e.Cancel = true;     // prevent immediate process kill
            cts.Cancel();        // signal graceful shutdown
        }

        Console.CancelKeyPress += handler;

        if (args.Length == 0)
        {
            Console.WriteLine("Usage: Sorter --input <file> --output <file> [--chunk-lines <n>]");
            return 2;
        }

        string? tempDir = null;

        try
        {
            var options = OptionsParser.Parse(args);

            tempDir = Path.Combine(Path.GetTempPath(), "filesorter_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);

            Console.WriteLine($"TempDir: {tempDir}");

            var metrics = await new LineSorter(options.ChunkSizeLines)
                .SortAsync(
                    options.InputPath,
                    options.OutputPath,
                    tempDir,
                    cts.Token);

            Console.WriteLine("DONE");
            PrintMetrics(metrics, options.InputPath);

            return 0;
        }
        catch (OperationCanceledException)
        {
            Console.Error.WriteLine("Operation cancelled");
            return 130; // standard SIGINT exit code
        }
        catch (ArgumentException ex)
        {
            Console.Error.WriteLine(ex.Message);
            return 2;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("Unexpected error: " + ex);
            return 1;
        }
        finally
        {
            Console.CancelKeyPress -= handler;

            if (tempDir != null && Directory.Exists(tempDir))
                Directory.Delete(tempDir, true);
        }
    }

    static void PrintMetrics(SortMetrics metrics, string inputPath)
    {
        static string F(TimeSpan t) => t.ToString(@"hh\:mm\:ss\.fff");

        Console.WriteLine("Metrics:");
        Console.WriteLine($"  Chunking: {F(metrics.Chunking)}");
        Console.WriteLine($"  Merge:    {F(metrics.Merge)}");
        Console.WriteLine($"  Total:    {F(metrics.Total)}");

        var fileSize = new FileInfo(inputPath).Length;
        var mb = fileSize / (1024.0 * 1024.0);

        var throughput = metrics.Total.TotalSeconds > 0
            ? mb / metrics.Total.TotalSeconds
            : 0;

        Console.WriteLine($"  Throughput: {throughput:F2} MB/s");
    }
}