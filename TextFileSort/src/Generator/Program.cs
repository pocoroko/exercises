using System.Runtime.CompilerServices;
[assembly: InternalsVisibleTo("Tests")]
[assembly: InternalsVisibleTo("Benchmark")]

namespace Generator;

internal class Program
{
    static async Task<int> Main(string[] args)
    {
        using var cts = new CancellationTokenSource();

        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;     // prevent immediate process kill
            cts.Cancel();        // signal graceful shutdown
        };

        if (args.Length == 0)
        {
            Console.WriteLine("Usage: Generator --size <bytes> [options]");
            return 2;
        }

        try
        {
            var options = OptionsParser.Parse(args);

            switch (options.Mode)
            {
                case GeneratorMode.Sync:
                    FileGenerator.Generate(options, cts.Token);
                    break;

                case GeneratorMode.Parallel:
                    FileGeneratorParallel.Generate(options, cts.Token);
                    break;

                case GeneratorMode.Async:
                    await FileGeneratorAsync.Generate(options, cts.Token);
                    break;
            }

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
            Console.Error.WriteLine("Unexpected error: " + ex.Message);
            return 1;
        }
    }
}