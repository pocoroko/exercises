using System.Globalization;

namespace Sorter;

internal sealed class OptionsParams
{
    public string InputPath { get; init; } = "output.txt";
    public string OutputPath { get; init; } = "output-sorted.txt";

    public int ChunkSizeLines { get; init; } = 2_000_000;
}

internal static class OptionsParser
{
    public static Options Parse(string[] args)
    {
        var dict = ParseArgs(args);
        var defaults = new OptionsParams();

        var p = new OptionsParams
        {
            InputPath = GetString(dict, "--input") ?? defaults.InputPath,
            OutputPath = GetString(dict, "--output") ?? defaults.OutputPath,
            ChunkSizeLines = GetInt(dict, "--chunk-lines") ?? defaults.ChunkSizeLines
        };

        return new Options(p);
    }

    static Dictionary<string, string?> ParseArgs(string[] args)
    {
        var dict = new Dictionary<string, string?>(args.Length / 2);

        for (int i = 0; i < args.Length; i++)
        {
            var key = args[i];

            if (!key.StartsWith("--"))
                throw new ArgumentException($"Invalid argument: {key}");

            if (i + 1 < args.Length && !args[i + 1].StartsWith("--"))
            {
                dict[key] = args[i + 1];
                i++;
            }
            else
            {
                dict[key] = null;
            }
        }

        return dict;
    }

    static string? GetString(Dictionary<string, string?> o, string key) =>
        o.TryGetValue(key, out var v) && !string.IsNullOrEmpty(v) ? v : null;

    static int? GetInt(Dictionary<string, string?> o, string key)
    {
        if (!o.TryGetValue(key, out var v) || string.IsNullOrEmpty(v))
            return null;

        if (!int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out var r))
            throw new ArgumentException($"Invalid {key}");

        return r;
    }
}
