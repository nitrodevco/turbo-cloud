using System.Collections.Generic;
using FluentAssertions;
using Turbo.Primitives.Packs;
using Xunit;

namespace Turbo.Tests.Packs;

/// <summary>
/// What a pack writes for the clothing, effects and pets a hotel numbers itself
/// (<see cref="ContentNumbers"/>), and the numbers another hotel reads back from it.
/// </summary>
public sealed class ContentNumbersTests
{
    /// <summary>A hotel with a jacket and an effect of its own, where Habbo's hat 3001, colour 92 and effect 116 had to move.</summary>
    private static ContentNumbers Hotel(int jacket = 20_005, int effect = 500) =>
        new(
            new Dictionary<ContentNumberKind, ContentNumberTable>
            {
                [ContentNumberKind.Piece] = new(
                    new() { [jacket] = "neon-jacket.v2" },
                    new() { [3001] = 20_900 }
                ),
                [ContentNumberKind.Color] = new([], new() { [92] = 5_001 }),
                [ContentNumberKind.Effect] = new(
                    new() { [effect] = "NeonGlow" },
                    new() { [116] = 300 }
                ),
            }
        );

    [Theory]
    [InlineData("hd-180-1.cc-20005-92-1408", "hd-180-1.cc-{neon-jacket.v2}-92-1408")]
    // Habbo's own go by Habbo's numbers, whatever they are here.
    [InlineData("ha-20900-5001.hd-180-1", "ha-3001-92.hd-180-1")]
    [InlineData("cc-20005", "cc-{neon-jacket.v2}")]
    // What is no outfit is left as it is.
    [InlineData("", "")]
    [InlineData("hd", "hd")]
    public void An_outfit_names_the_hotels_own_piece_and_Habbos_by_Habbos_number(
        string hotels,
        string packs
    )
    {
        Hotel().ToPack().Figure(hotels).Should().Be(packs);
    }

    [Fact]
    public void An_outfit_is_worn_in_another_hotels_numbers()
    {
        var toHotel = Hotel(jacket: 20_077).ToHotel();

        toHotel
            .Figure("hd-180-1.cc-{Neon-Jacket.V2}-92-66.ha-3001-92")
            .Should()
            .Be("hd-180-1.cc-20077-5001-66.ha-20900-5001");
        toHotel.Missing.Should().BeEmpty();
        toHotel.Refusal.Should().BeNull();
    }

    [Fact]
    public void A_piece_the_hotel_has_not_is_missing_and_the_rest_of_the_outfit_stays()
    {
        var toHotel = Hotel().ToHotel();

        toHotel.Figure("hd-180-1.cc-{green-coat}-92.lg-270-82").Should().Be("hd-180-1.lg-270-82");
        // Asked for twice, missing once.
        toHotel.Figure("cc-{green-coat}-1");
        toHotel.Missing.Should().Equal(ContentNames.ClothingPiece("green-coat"));
        toHotel.Refusal.Should().Be("The hotel has no piece of clothing green-coat.");
    }

    [Fact]
    public void An_effect_is_named_by_its_library_in_one_case()
    {
        var hotel = Hotel();

        hotel.ToPack().Token(ContentNumberKind.Effect, "500").Should().Be("{neonglow}");
        hotel.ToPack().Token(ContentNumberKind.Effect, "300").Should().Be("116");
        hotel.ToHotel().Token(ContentNumberKind.Effect, "{NEONGLOW}").Should().Be("500");
        hotel.ToHotel().Token(ContentNumberKind.Effect, "116").Should().Be("300");
        // A kind it has none of its own in, and what is no number.
        hotel.ToPack().Token(ContentNumberKind.Pet, "15").Should().Be("15");
        hotel.ToPack().Token(ContentNumberKind.Effect, "-1").Should().Be("-1");
    }

    [Theory]
    [InlineData("15 4 9 0 77", "16 4 9 0 77")]
    [InlineData(" 15", " 16")]
    [InlineData("", "")]
    public void Only_the_first_field_of_a_pets_look_is_its_type(string given, string written)
    {
        var translation = new ContentTranslation((_, token) => token == "15" ? "16" : token);

        translation.FirstField(ContentNumberKind.Pet, given).Should().Be(written);
    }
}
