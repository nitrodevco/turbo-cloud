using FluentAssertions;
using Orleans;
using Turbo.Database.Entities.Players;
using Turbo.Players.Grains.Wardrobe;
using Turbo.Primitives.Players;
using Turbo.Primitives.Players.Enums;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Players;

/// <summary>
/// An outfit is saved as long as a player may wear it. It was cut off at 100 characters, which
/// fourteen pieces in two colours each pass: saving one did nothing, and said nothing.
/// </summary>
public sealed class PlayerWardrobeGrainTests : IDisposable
{
    private readonly SqliteDb _db = new();
    private readonly Fakes _fakes = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public PlayerWardrobeGrainTests() =>
        _db.Insert(
            new PlayerEntity
            {
                Id = 1,
                Name = "player-1",
                Figure = "hd-180-1",
                Gender = AvatarGenderType.Male,
                PlayerStatus = PlayerStatusType.Offline,
            }
        );

    public void Dispose() => _db.Dispose();

    [Fact]
    public async Task An_outfit_of_only_the_hotels_own_clothing_is_saved_and_there_the_next_time()
    {
        string[] kinds =
        [
            "hd",
            "hr",
            "ch",
            "lg",
            "sh",
            "ha",
            "he",
            "ea",
            "fa",
            "ca",
            "wa",
            "cc",
            "cp",
            "bds",
        ];
        var outfit = string.Join('.', kinds.Select(kind => $"{kind}-99998-9999-9999"));

        outfit.Length.Should().BeInRange(101, PlayerFigures.MAX_LENGTH);
        (await (await WardrobeAsync()).SaveOutfitAsync(1, outfit, AvatarGenderType.Male, Ct))
            .Should()
            .BeTrue();

        (await (await WardrobeAsync()).GetOutfitsAsync(Ct))
            .Should()
            .ContainSingle()
            .Which.Figure.Should()
            .Be(outfit);
        typeof(PlayerOutfitEntity)
            .GetProperty(nameof(PlayerOutfitEntity.Figure))!
            .GetCustomAttributes(inherit: false)
            .OfType<System.ComponentModel.DataAnnotations.MaxLengthAttribute>()
            .Single()
            .Length.Should()
            .Be(PlayerFigures.MAX_LENGTH, "the column holds what the grain takes");
    }

    [Fact]
    public async Task An_outfit_longer_than_a_look_may_be_is_refused()
    {
        var wardrobe = await WardrobeAsync();

        (
            await wardrobe.SaveOutfitAsync(
                1,
                new string('a', PlayerFigures.MAX_LENGTH + 1),
                AvatarGenderType.Male,
                Ct
            )
        )
            .Should()
            .BeFalse();
        (await wardrobe.GetOutfitsAsync(Ct)).Should().BeEmpty();
    }

    private async Task<PlayerWardrobeGrain> WardrobeAsync()
    {
        var grain = GrainHarness.Create<PlayerWardrobeGrain>(_fakes, _db);

        await ((Grain)grain).OnActivateAsync(Ct);

        return grain;
    }
}
