using Generator;

namespace Tests;

public class OptionsParserTests
{
    // ---------------- MINIMAL ----------------

    [Fact]
    public void Parse_EmptyArgs_ShouldUseDefaults()
    {
        var o = OptionsParser.Parse([]);

        Assert.NotNull(o);
        Assert.Equal(GeneratorMode.Sync, o.Mode);
    }

    // ---------------- BASIC MAPPING ----------------

    [Fact]
    public void Parse_ShouldMap_AllValues()
    {
        var args = new[]
        {
            "--output", "file.txt",
            "--size", "1000",
            "--dup-pool", "10",
            "--dup-rate", "0.25",
            "--min-int", "1",
            "--max-int", "10",
            "--min-str", "5",
            "--max-str", "20",
            "--mode", "parallel"
        };

        var o = OptionsParser.Parse(args);

        Assert.Equal("file.txt", o.OutputPath);
        Assert.Equal(1000, o.TargetSizeBytes);
        Assert.Equal(10, o.DupPoolSize);
        Assert.Equal(0.25, o.DupRate);
        Assert.Equal(1, o.MinNumber);
        Assert.Equal(10, o.MaxNumber);
        Assert.Equal(5, o.MinStringLength);
        Assert.Equal(20, o.MaxStringLength);
        Assert.Equal(GeneratorMode.Parallel, o.Mode);
    }

    // ---------------- MODE ----------------

    [Theory]
    [InlineData("sync", "sync")]
    [InlineData("parallel", "parallel")]
    [InlineData("async", "async")]
    public void Parse_Mode_ShouldMapCorrectly(string input, string expected)
    {
        var o = OptionsParser.Parse(["--mode", input]);

        Assert.Equal(expected.ToLower(), o.Mode.ToString().ToLower());
    }

    [Fact]
    public void Parse_ModeInvalid_ShouldThrow()
    {
        var args = new[] { "--mode", "invalid" };

        Assert.Throws<ArgumentException>(() => OptionsParser.Parse(args));
    }

    // ---------------- PARTIAL INPUT ----------------

    [Fact]
    public void Parse_MissingValues_ShouldFallbackToDefaults()
    {
        var args = new[] { "--size", "5000" };

        var o = OptionsParser.Parse(args);

        Assert.Equal(5000, o.TargetSizeBytes);
        Assert.Equal(GeneratorMode.Sync, o.Mode);
    }

    // ---------------- INVALID NUMBERS ----------------

    [Theory]
    [InlineData("--dup-pool")]
    [InlineData("--min-int")]
    [InlineData("--max-int")]
    [InlineData("--min-str")]
    [InlineData("--max-str")]
    public void Parse_InvalidInt_ShouldThrow(string key)
    {
        var args = new[] { key, "abc" };

        Assert.Throws<ArgumentException>(() => OptionsParser.Parse(args));
    }

    [Fact]
    public void Parse_InvalidLong_ShouldThrow()
    {
        var args = new[] { "--size", "not-a-number" };

        Assert.Throws<ArgumentException>(() => OptionsParser.Parse(args));
    }

    [Fact]
    public void Parse_InvalidDouble_ShouldThrow()
    {
        var args = new[] { "--dup-rate", "NaN!" };

        Assert.Throws<ArgumentException>(() => OptionsParser.Parse(args));
    }

    // ---------------- EMPTY VALUE ----------------

    [Fact]
    public void Parse_EmptyValue_ShouldUseDefault()
    {
        var args = new[] { "--size" };

        var o = OptionsParser.Parse(args);

        Assert.True(o.TargetSizeBytes > 0);
    }

    // ---------------- UNKNOWN KEYS ----------------

    [Fact]
    public void Parse_UnknownKeys_ShouldBeIgnored()
    {
        var args = new[]
        {
            "--unknown", "123",
            "--size", "100"
        };

        var o = OptionsParser.Parse(args);

        Assert.Equal(100, o.TargetSizeBytes);
    }

    // ---------------- LAST VALUE WINS ----------------

    [Fact]
    public void Parse_DuplicateKeys_LastWins()
    {
        var args = new[]
        {
            "--size", "100",
            "--size", "200"
        };

        var o = OptionsParser.Parse(args);

        Assert.Equal(200, o.TargetSizeBytes);
    }

    // ---------------- ORDER ----------------

    [Fact]
    public void Parse_Order_ShouldNotMatter()
    {
        var args = new[]
        {
            "--max-int", "10",
            "--output", "x.txt",
            "--min-int", "1"
        };

        var o = OptionsParser.Parse(args);

        Assert.Equal("x.txt", o.OutputPath);
        Assert.Equal(1, o.MinNumber);
        Assert.Equal(10, o.MaxNumber);
    }
}