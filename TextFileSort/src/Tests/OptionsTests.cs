using Generator;

namespace Tests;

public class OptionsTests
{
    private static Options Valid() => new()
    {
        OutputPath = "test.txt",
        TargetSizeBytes = 1_000_000,

        DupPoolSize = 100,
        DupRate = 0.5,

        MinNumber = 1,
        MaxNumber = 100,

        MinStringLength = 5,
        MaxStringLength = 20
    };

    // ---------------- VALID CASE ----------------

    [Fact]
    public void Validate_ValidOptions_ShouldSucceed()
    {
        var o = Valid();

        o.Validate();

        Assert.Equal("test.txt", o.OutputPath);
        Assert.Equal(1_000_000, o.TargetSizeBytes);
    }

    // ---------------- OUTPUT PATH ----------------

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Validate_InvalidOutputPath_ShouldThrow(string path)
    {
        var o = Valid() with { OutputPath = path };

        Assert.Throws<ArgumentException>(() => o.Validate());
    }

    // ---------------- SIZE ----------------

    [Fact]
    public void Validate_SizeZero_ShouldThrow()
    {
        var o = Valid() with { TargetSizeBytes = 0 };

        Assert.Throws<ArgumentException>(() => o.Validate());
    }

    // ---------------- DUP POOL ----------------

    [Fact]
    public void Validate_DupPoolZero_ShouldThrow()
    {
        var o = Valid() with { DupPoolSize = 0 };

        Assert.Throws<ArgumentException>(() => o.Validate());
    }

    [Fact]
    public void Validate_DupPoolTooLarge_ShouldThrow()
    {
        var o = Valid() with { DupPoolSize = 2_000_000 };

        Assert.Throws<ArgumentException>(() => o.Validate());
    }

    // ---------------- DUP RATE ----------------

    [Theory]
    [InlineData(-0.1)]
    [InlineData(1.1)]
    public void Validate_InvalidDupRate_ShouldThrow(double rate)
    {
        var o = Valid() with { DupRate = rate };

        Assert.Throws<ArgumentOutOfRangeException>(() => o.Validate());
    }

    // ---------------- NUMBERS ----------------

    [Fact]
    public void Validate_MinNumberGreaterThanMax_ShouldThrow()
    {
        var o = Valid() with
        {
            MinNumber = 10,
            MaxNumber = 5
        };

        Assert.Throws<ArgumentException>(() => o.Validate());
    }

    // ---------------- STRING LENGTH ----------------

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Validate_MinStringLengthInvalid_ShouldThrow(int value)
    {
        var o = Valid() with { MinStringLength = value };

        Assert.Throws<ArgumentException>(() => o.Validate());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Validate_MaxStringLengthInvalid_ShouldThrow(int value)
    {
        var o = Valid() with { MaxStringLength = value };

        Assert.Throws<ArgumentException>(() => o.Validate());
    }

    [Fact]
    public void Validate_MinStringGreaterThanMax_ShouldThrow()
    {
        var o = Valid() with
        {
            MinStringLength = 20,
            MaxStringLength = 10
        };

        Assert.Throws<ArgumentException>(() => o.Validate());
    }

    [Fact]
    public void Validate_MaxStringTooLarge_ShouldThrow()
    {
        var o = Valid() with { MaxStringLength = 129 };

        Assert.Throws<ArgumentException>(() => o.Validate());
    }

    // ---------------- BOUNDARY ----------------

    [Fact]
    public void Validate_BoundaryValues_ShouldWork()
    {
        var o = new Options
        {
            OutputPath = "a",
            TargetSizeBytes = 1,

            DupPoolSize = 1,
            DupRate = 0,

            MinNumber = int.MinValue,
            MaxNumber = int.MaxValue,

            MinStringLength = 1,
            MaxStringLength = 128
        };

        o.Validate();

        Assert.NotNull(o);
    }
}