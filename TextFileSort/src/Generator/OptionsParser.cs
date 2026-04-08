using System.Globalization;

namespace Generator;

internal static class OptionsParser
{
    public static Options Parse(string[] args)
    {
        var dict = ParseArgs(args);

        var o = new Options();

        if (GetString(dict, "--output") is { } s)
            o = o with { OutputPath = s };

        if (GetLong(dict, "--size") is { } l)
            o = o with { TargetSizeBytes = l };

        if (GetInt(dict, "--dup-pool") is { } dp)
            o = o with { DupPoolSize = dp };

        if (GetDouble(dict, "--dup-rate") is { } dr)
            o = o with { DupRate = dr };

        if (GetInt(dict, "--min-int") is { } min)
            o = o with { MinNumber = min };

        if (GetInt(dict, "--max-int") is { } max)
            o = o with { MaxNumber = max };

        if (GetInt(dict, "--min-str") is { } mins)
            o = o with { MinStringLength = mins };

        if (GetInt(dict, "--max-str") is { } maxs)
            o = o with { MaxStringLength = maxs };

        if (GetMode(dict, "--mode") is { } mode)
            o = o with { Mode = mode };

        o.Validate();
        return o;
    }

    private static Dictionary<string, string> ParseArgs(string[] args)
    {
        var dict = new Dictionary<string, string>(args.Length / 2);

        for (int i = 0; i < args.Length; i++)
        {
            var key = args[i];

            if (!key.StartsWith("--"))
                continue;

            if (i + 1 < args.Length && !args[i + 1].StartsWith("--"))
            {
                dict[key] = args[i + 1];
                i++;
            }
            else
            {
                dict[key] = "";
            }
        }

        return dict;
    }

    private static string? GetString(Dictionary<string, string> o, string key) =>
        o.TryGetValue(key, out var v) && !string.IsNullOrEmpty(v) ? v : null;

    private static int? GetInt(Dictionary<string, string> o, string key)
    {
        if (!o.TryGetValue(key, out var v) || string.IsNullOrEmpty(v))
            return null;

        if (!int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out var r))
            throw new ArgumentException($"Invalid {key}");

        return r;
    }

    private static long? GetLong(Dictionary<string, string> o, string key)
    {
        if (!o.TryGetValue(key, out var v) || string.IsNullOrEmpty(v))
            return null;

        if (!long.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out var r))
            throw new ArgumentException($"Invalid {key}");

        return r;
    }

    private static double? GetDouble(Dictionary<string, string> o, string key)
    {
        if (!o.TryGetValue(key, out var v) || string.IsNullOrEmpty(v))
            return null;

        if (!double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var r))
            throw new ArgumentException($"Invalid {key}");

        return r;
    }

    private static GeneratorMode? GetMode(Dictionary<string, string> o, string key)
    {
        if (!o.TryGetValue(key, out var v) || string.IsNullOrEmpty(v))
            return null;

        return v.ToLowerInvariant() switch
        {
            "sync" => GeneratorMode.Sync,
            "parallel" => GeneratorMode.Parallel,
            "async" => GeneratorMode.Async,
            _ => throw new ArgumentException($"Invalid {key}: {v}, expected [sync|parallel|async]")
        };
    }
}