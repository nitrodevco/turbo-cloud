using FluentAssertions;
using Turbo.Primitives.Catalog;
using Xunit;

namespace Turbo.Tests.Catalog;

/// <summary>
/// The name keys Habbo sells Builders Club by (read on its catalogue, 2026-12-25): all that says
/// what such an offer gives, as it is sent with no products.
/// </summary>
public sealed class BuildersClubProductCodesTests
{
    [Theory]
    [InlineData("builders_club_14_days", 14, 0)]
    [InlineData("builders_club_31_days", 31, 0)]
    [InlineData("loyalty_bc_31_days", 31, 0)]
    [InlineData("builders_club_1_month", 31, 0)]
    [InlineData("builders_club_3_months", 93, 0)]
    [InlineData("builders_club_31_days_BR", 31, 0)]
    [InlineData("builders_club_addon_45furnis", 0, 45)]
    [InlineData("builders_club_addon_600furnis", 0, 600)]
    public void AKey_SaysWhatTheOfferGives(string code, int days, int furni)
    {
        BuildersClubProductCodes
            .TryRead(code, out var readDays, out var readFurni)
            .Should()
            .BeTrue();
        (readDays, readFurni).Should().Be((days, furni));
        BuildersClubProductCodes.IsShownWithoutProducts(code).Should().BeTrue();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("chair")]
    [InlineData("habbo_club_31_days")]
    [InlineData("builders_club_0_days")]
    [InlineData("builders_club_addon_furnis")]
    public void AnyOtherKey_SaysNothing(string? code) =>
        BuildersClubProductCodes.TryRead(code, out _, out _).Should().BeFalse();

    [Fact]
    public void AnUpgrade_IsNamedAsHabboNamesIt() =>
        BuildersClubProductCodes.ForUpgrade(250).Should().Be("builders_club_addon_250furnis");
}
