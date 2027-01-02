using System.Text;
using System.Text.Json.Nodes;
using FluentAssertions;
using Turbo.Assets.Conversion;
using Turbo.Assets.Nitro;
using Xunit;

namespace Turbo.Tests.Assets;

/// <summary>
/// An effect library names its effect's number in its animation, its sprites and its pictures:
/// an effect the hotel knows by another number is renamed in all of them, in its own library
/// and in any that draws from its pictures.
/// </summary>
public sealed class EffectLibraryNumbersTests
{
    private const string LIB = "Spotlight";

    [Fact]
    public void a_library_is_the_effect_its_animation_is_named_for()
    {
        EffectLibraryNumbers.Read(Read(EffectBundles.Effect(LIB, 33)), LIB).Should().Be(33);
        // The number is the animation's, not that of the pictures it is drawn from.
        EffectLibraryNumbers.Read(Read(EffectBundles.Borrowing(LIB, 51, 49)), LIB).Should().Be(51);
        EffectLibraryNumbers.Read(Read(EffectBundles.Dance(LIB)), LIB).Should().BeNull();
    }

    [Fact]
    public void an_effect_the_hotel_knows_by_another_number_is_renamed_wherever_its_library_names_it()
    {
        var renamed = EffectLibraryNumbers.Renumber(
            Read(EffectBundles.Effect(LIB, 33)),
            LIB,
            new Dictionary<int, int> { [33] = 40 }
        );

        EffectLibraryNumbers.Read(renamed, LIB).Should().Be(40);
        Data(renamed)
            .ToJsonString()
            .Should()
            .Be(
                """{"type":"fx","assets":[{"name":"h_std_fx40_1_0_0"},{"name":"h_std_fx40_1_2_0","source":"h_std_fx40_1_0_0"}],"aliases":[{"name":"h_std_fx40_1_4_0","link":"h_std_fx40_1_0_0"}],"animations":[{"name":"fx.40","sprites":[{"id":"avatar"},{"id":"fx40_1","member":"std_fx40_1","directions":1}],"adds":[{"id":"fx40_1","align":"top","base":"1"}],"frames":[{"fxs":[{"id":"fx40_1","frame":0}]}]}]}"""
            );
        // The sheet names a frame with the library's name in front, which stays.
        Frames(renamed).Should().Equal($"{LIB}_h_std_fx40_1_0_0");
    }

    [Fact]
    public void only_the_effects_number_is_renamed_and_a_library_that_names_none_is_left_as_it_is()
    {
        // 330 starts like 33 and is another effect.
        var other = Read(EffectBundles.Effect(LIB, 330));

        EffectLibraryNumbers
            .Renumber(other, LIB, new Dictionary<int, int> { [33] = 40 })
            .Should()
            .BeSameAs(other);
        EffectLibraryNumbers
            .Renumber(other, LIB, new Dictionary<int, int>())
            .Should()
            .BeSameAs(other);
    }

    [Fact]
    public void a_library_drawn_from_a_renamed_effects_pictures_names_them_by_the_new_number()
    {
        // Habbo's effect 51 is drawn from 49's pictures; the hotel knows 49 as 60.
        var renamed = EffectLibraryNumbers.Renumber(
            Read(EffectBundles.Borrowing(LIB, 51, 49)),
            LIB,
            new Dictionary<int, int> { [49] = 60 }
        );
        var animation = Data(renamed)["animations"]![0]!;

        animation["name"]!.GetValue<string>().Should().Be("fx.51");
        animation["sprites"]![1]!
            .ToJsonString()
            .Should()
            .Be("""{"id":"fx51_1","member":"std_fx60_1","directions":1}""");
    }

    [Fact]
    public void a_library_of_the_hotels_own_becomes_another_effect_with_the_pictures_it_carries()
    {
        var renamed = EffectLibraryNumbers.RenumberOwn(
            Read(EffectBundles.Effect(LIB, 33)),
            LIB,
            40
        );

        EffectLibraryNumbers.Read(renamed, LIB).Should().Be(40);
        NitroPictureNamesOf(renamed).Should().OnlyContain(x => x.Contains("fx40_"));
        Frames(renamed).Should().Equal($"{LIB}_h_std_fx40_1_0_0");

        // It is that effect already, or no numbered effect: the same bundle.
        EffectLibraryNumbers.RenumberOwn(renamed, LIB, 40).Should().BeSameAs(renamed);

        var dance = Read(EffectBundles.Dance(LIB));

        EffectLibraryNumbers.RenumberOwn(dance, LIB, 40).Should().BeSameAs(dance);
    }

    [Fact]
    public void a_library_that_carries_no_pictures_of_its_number_keeps_the_names_of_those_it_draws_from()
    {
        // Its pictures are another library's, which is not renamed with it.
        var renamed = EffectLibraryNumbers.RenumberOwn(
            Read(EffectBundles.Borrowing(LIB, 51, 49)),
            LIB,
            70
        );
        var animation = Data(renamed)["animations"]![0]!;

        animation["name"]!.GetValue<string>().Should().Be("fx.70");
        animation["sprites"]![1]!["member"]!.GetValue<string>().Should().Be("std_fx49_1");
    }

    private static NitroBundle Read(byte[] bundle) => NitroBundle.Read(bundle);

    private static JsonObject Data(NitroBundle bundle) =>
        JsonNode.Parse(Encoding.UTF8.GetString(bundle.Files[$"{LIB}.json"]))!.AsObject();

    private static IEnumerable<string> Frames(NitroBundle bundle) =>
        JsonNode.Parse(Encoding.UTF8.GetString(bundle.Files[$"{LIB}_spritesheet.json"]))!["frames"]!
            .AsObject()
            .Select(x => x.Key);

    /// <summary>Every name the library has for a picture: its assets', what each is drawn from, and its other names.</summary>
    private static IEnumerable<string> NitroPictureNamesOf(NitroBundle bundle)
    {
        var data = Data(bundle);

        foreach (var asset in data["assets"]!.AsArray())
        {
            yield return asset!["name"]!.GetValue<string>();

            if (asset["source"] is { } source)
                yield return source.GetValue<string>();
        }

        foreach (var alias in data["aliases"]!.AsArray())
        {
            yield return alias!["name"]!.GetValue<string>();
            yield return alias["link"]!.GetValue<string>();
        }
    }
}
