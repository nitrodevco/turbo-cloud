using Turbo.Primitives.Furniture;
using Xunit;

namespace Turbo.Tests.Furniture;

/// <summary>A pure client-facing table: rejections first, as the client reacts worst to those.</summary>
public class DimmerStatesTests
{
    [Theory]
    [InlineData("")] // empty
    [InlineData("000000")] // no leading hash
    [InlineData("#00000")] // one digit short
    [InlineData("#0000000")] // one digit long
    [InlineData("#00000G")] // not hexadecimal
    public void IsValidColor_RejectsAnythingElse(string color) =>
        Assert.False(DimmerStates.IsValidColor(color));

    [Theory]
    [InlineData("#000000")]
    [InlineData("#FFFFFF")]
    [InlineData("#0a1B2c")]
    public void IsValidColor_AcceptsSixDigitHex(string color) =>
        Assert.True(DimmerStates.IsValidColor(color));

    [Theory]
    [InlineData("2,1,2,#74F5F5,200")]
    [InlineData("1,3,1,#000000,76")]
    [InlineData("2,2,1,#FFFFFF,255,true")]
    public void A_composed_line_reads_back_as_it_was(string line)
    {
        Assert.True(DimmerStates.TryParse(line, out var state, out var preset));
        Assert.Equal(line, DimmerStates.Compose(state, preset));
    }

    [Fact]
    public void A_line_is_held_to_what_the_client_draws()
    {
        Assert.False(DimmerStates.TryParse(null, out _, out _));
        Assert.False(DimmerStates.TryParse("2,1,1,#000000", out _, out _));
        Assert.True(DimmerStates.TryParse("7,9,x,red,9000", out var state, out var preset));
        Assert.Equal("1,3,1,#000000,255", DimmerStates.Compose(state, preset));
    }
}
