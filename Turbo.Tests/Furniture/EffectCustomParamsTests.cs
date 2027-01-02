using FluentAssertions;
using Turbo.Primitives.Furniture;
using Xunit;

namespace Turbo.Tests.Furniture;

/// <summary>
/// Habbo's furni data names an effect by Habbo's number in the params of the furni that put it
/// on. Each logic that reads one says where it is, so an import can write the hotel's number
/// there and leave every other field as it is.
/// </summary>
public sealed class EffectCustomParamsTests
{
    // Habbo's 116 is the hotel's 300, and Habbo's 23 its 301.
    private static readonly Dictionary<int, int> MOVED = new() { [116] = 300, [23] = 301 };

    [Theory]
    // The first field of a furni that puts one effect on.
    [InlineData("effect_box", "116", "300")]
    [InlineData("effect_area", "116,1", "300,1")]
    [InlineData("effect_provider", " 116 ", "300")]
    [InlineData("effect_tile", "116", "300")]
    [InlineData("effect_trap", "116,3000", "300,3000")]
    [InlineData("effect_area_directional", "116,2", "300,2")]
    // Only the first: a later field that reads the same is something else.
    [InlineData("effect_area", "30,116", "30,116")]
    // A tag field's four effects, and not the game's number after them.
    [InlineData("tag_field", "38,116,45,23,116", "38,300,45,301,116")]
    // A saddle's last of five, and not the numbers before it.
    [InlineData("pet_saddle", "116 4 10 0 116", "116 4 10 0 300")]
    // What each combination of a totem gives, and not the states that make it.
    [InlineData(
        "totem_planet",
        "(2,5,2=23),(116,23,0=24), ( 9 , 12 , 1 = 116 )",
        "(2,5,2=301),(116,23,0=24), ( 9 , 12 , 1 = 300 )"
    )]
    public void an_effect_is_written_in_the_hotels_number_where_the_logic_reads_one(
        string logic,
        string habbos,
        string hotels
    )
    {
        EffectCustomParams.Names(logic).Should().BeTrue();
        EffectCustomParams.InHotelNumbers(logic, habbos, MOVED).Should().Be(hotels);
    }

    [Theory]
    // A logic that reads no effect from its params.
    [InlineData("vending_machine", "116")]
    [InlineData(null, "116")]
    // Params that are not the ones the reader takes: left for staff to see as they are.
    [InlineData("tag_field", "116,23")]
    [InlineData("pet_saddle", "116")]
    [InlineData("effect_box", "fx116")]
    // An effect that has Habbo's number here.
    [InlineData("effect_box", "117")]
    [InlineData("totem_planet", "(2,5,2=24)")]
    [InlineData("effect_box", "")]
    [InlineData("effect_box", null)]
    public void anything_else_is_the_very_text_given(string? logic, string? given)
    {
        EffectCustomParams.InHotelNumbers(logic, given, MOVED).Should().BeSameAs(given);
    }

    /// <summary>A pack names one of the hotel's own where its number stands, and each reader finds it there.</summary>
    [Theory]
    [InlineData("effect_box", "500", "{glow}")]
    [InlineData("tag_field", "38,500,45,39,500", "38,{glow},45,39,500")]
    [InlineData("pet_saddle", "15 4 9 0 500", "15 4 9 0 {glow}")]
    [InlineData("totem_planet", "(2,5,2=500),(0,1,0=24)", "(2,5,2={glow}),(0,1,0=24)")]
    public void an_effect_named_in_braces_is_where_its_number_was(
        string logic,
        string numbered,
        string named
    )
    {
        EffectCustomParams
            .Write(logic, numbered, x => x == "500" ? "{glow}" : x)
            .Should()
            .Be(named);
        EffectCustomParams
            .Write(logic, named, x => x == "{glow}" ? "500" : x)
            .Should()
            .Be(numbered);
    }

    [Fact]
    public void a_hotel_where_every_effect_has_habbos_number_changes_nothing()
    {
        const string GIVEN = "116";

        EffectCustomParams
            .InHotelNumbers("effect_box", GIVEN, new Dictionary<int, int>())
            .Should()
            .BeSameAs(GIVEN);
    }
}
