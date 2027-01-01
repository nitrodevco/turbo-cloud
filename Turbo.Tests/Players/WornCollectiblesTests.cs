using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Orleans;
using Turbo.Database.Entities.Furniture;
using Turbo.Database.Entities.Players;
using Turbo.Players.Figures;
using Turbo.Players.Grains;
using Turbo.Primitives.Figures;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Messages.Outgoing.Room.Engine;
using Turbo.Primitives.Players.Enums;
using Turbo.Primitives.Players.Grains;
using Turbo.Primitives.Players.Snapshots;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Snapshots.Avatars;
using Turbo.Rooms.Configuration;
using Turbo.Rooms.Grains.Modules;
using Turbo.Rooms.Providers;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Players;

/// <summary>
/// The collectibles a user wears (client feature <c>avatar_collectibles</c>): the numbered
/// clothing in their figure. A limited clothing furni is used up when it is bound, so its number
/// and series size are kept with each figure set it gives (<c>player_figure_sets</c>); the
/// player grain reads the numbered sets in the figure with the figure, hands them on in its
/// summary, and the room carries them in the Users and UserChange packets. Every user used to
/// be sent an empty block.
/// </summary>
public sealed class WornCollectiblesTests : IDisposable
{
    private const int PLAYER = 44;
    private const int LIMITED_KIND = 19285;
    private const int ORDINARY_KIND = 19286;
    private const int WORN_NUMBERED = 6621;
    private const int ALSO_GIVEN = 6622;
    private const int WORN_ORDINARY = 6630;
    private const int OWNED_NUMBERED_NOT_WORN = 6640;
    private const int AVATAR = 5;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly SqliteDb _db = new();
    private readonly Fakes _fakes = new();
    private readonly PlayerClothingService _clothing;

    public WornCollectiblesTests()
    {
        _clothing = new PlayerClothingService(
            _db,
            _fakes.Create<IGrainFactory>(),
            NullLogger<IPlayerClothingService>.Instance
        );

        _db.Insert(
            new PlayerEntity
            {
                Id = PLAYER,
                Name = "collector",
                Figure = Figure(WORN_NUMBERED, WORN_ORDINARY),
                Gender = AvatarGenderType.Male,
                PlayerStatus = PlayerStatusType.Offline,
            }
        );
        _db.Insert(ClothingFurni(LIMITED_KIND, "clothing_ltd_cape"));
        _db.Insert(ClothingFurni(ORDINARY_KIND, "clothing_cape"));
    }

    public void Dispose() => _db.Dispose();

    [Fact]
    public async Task A_limited_furni_numbers_every_set_it_gives_and_an_ordinary_one_none()
    {
        await _clothing.BindFurnitureAsync(
            PLAYER,
            LIMITED_KIND,
            [WORN_NUMBERED, ALSO_GIVEN],
            7,
            50,
            Ct
        );
        await _clothing.BindFurnitureAsync(PLAYER, ORDINARY_KIND, [WORN_ORDINARY], 0, 0, Ct);

        (await RowsAsync())
            .Should()
            .Equal((WORN_NUMBERED, 7, 50), (ALSO_GIVEN, 7, 50), (WORN_ORDINARY, 0, 0));
        (await _clothing.GetNumberedAsync(PLAYER, Ct))
            .Select(x => (x.SetId, x.SerialNumber, x.SeriesSize))
            .Should()
            .Equal((WORN_NUMBERED, 7, 50), (ALSO_GIVEN, 7, 50));
        (await _clothing.GetOwnedAsync(PLAYER, Ct))
            .Should()
            .BeEquivalentTo([WORN_NUMBERED, ALSO_GIVEN, WORN_ORDINARY]);
    }

    // Two copies of one limited clothing furni carry two numbers and give the same sets. The
    // set is the first copy's: the number a player has been shown wearing does not change under
    // them because they used up a second furni.
    [Fact]
    public async Task A_second_copy_with_another_number_leaves_the_first_number_in_place()
    {
        await _clothing.BindFurnitureAsync(PLAYER, LIMITED_KIND, [WORN_NUMBERED], 7, 50, Ct);
        await _clothing.BindFurnitureAsync(PLAYER, LIMITED_KIND, [WORN_NUMBERED], 3, 50, Ct);

        (await RowsAsync()).Should().Equal((WORN_NUMBERED, 7, 50));
        _fakes
            .Log.Of(nameof(IPlayerGrain.RefitFigureAsync))
            .Should()
            .ContainSingle("the second copy changed nothing there is to show");
    }

    [Fact]
    public async Task A_set_owned_without_a_number_takes_the_first_number_bound_to_it()
    {
        OwnsWithoutNumber(WORN_NUMBERED);

        (await _clothing.GetNumberedAsync(PLAYER, Ct))
            .Should()
            .BeEmpty("a row from before the numbers reads as not numbered");
        (await _clothing.GetOwnedAsync(PLAYER, Ct)).Should().BeEquivalentTo([WORN_NUMBERED]);

        await _clothing.BindFurnitureAsync(PLAYER, LIMITED_KIND, [WORN_NUMBERED], 7, 0, Ct);

        (await RowsAsync())
            .Should()
            .Equal([(WORN_NUMBERED, 7, 0)], "a series size that is not known stays zero");
    }

    [Fact]
    public async Task Binding_ordinary_clothing_has_nothing_to_show_in_a_room()
    {
        await _clothing.BindFurnitureAsync(PLAYER, ORDINARY_KIND, [WORN_ORDINARY], 0, 0, Ct);

        _fakes.Log.Of(nameof(IPlayerGrain.RefitFigureAsync)).Should().BeEmpty();
    }

    [Fact]
    public async Task The_block_lists_the_numbered_clothing_in_the_figure_and_nothing_else()
    {
        Owns(WORN_NUMBERED, 7, 50);
        OwnsWithoutNumber(WORN_ORDINARY);
        Owns(OWNED_NUMBERED_NOT_WORN, 3, 10);

        var grain = NewGrain();

        // As the grain comes up for whoever asks first: a room the player walks into.
        await ((Grain)grain).OnActivateAsync(Ct);

        (await grain.GetSummaryAsync(Ct))
            .Collectibles.Should()
            .BeEquivalentTo(Wearing((WORN_NUMBERED, 7, 50)));
    }

    [Fact]
    public async Task A_player_with_only_rows_from_before_the_numbers_wears_no_collectibles()
    {
        OwnsWithoutNumber(WORN_NUMBERED);
        OwnsWithoutNumber(WORN_ORDINARY);

        var grain = NewGrain();

        await ((Grain)grain).OnActivateAsync(Ct);

        (await grain.GetSummaryAsync(Ct))
            .Collectibles.Should()
            .BeSameAs(AvatarCollectiblesSnapshot.NONE);
    }

    [Fact]
    public async Task Changing_looks_tells_whoever_sees_the_player_the_new_block()
    {
        Owns(WORN_NUMBERED, 7, 50);
        Owns(OWNED_NUMBERED_NOT_WORN, 3, 10);

        var grain = NewGrain();

        await ((Grain)grain).OnActivateAsync(Ct);
        await grain.SetFigureAsync(
            Figure(OWNED_NUMBERED_NOT_WORN, WORN_NUMBERED),
            AvatarGenderType.Male,
            Ct
        );

        LastUpdate()
            .Collectibles.Should()
            .BeEquivalentTo(
                Wearing((OWNED_NUMBERED_NOT_WORN, 3, 10), (WORN_NUMBERED, 7, 50)),
                o => o.WithStrictOrdering(),
                "in the order the figure names them"
            );

        await grain.SetFigureAsync("hd-180-1", AvatarGenderType.Male, Ct);

        LastUpdate().Collectibles.Items.Should().BeEmpty("the numbered pieces came off");
    }

    // The look stays the same; what changed is that a piece in it has a number now.
    [Fact]
    public async Task Binding_a_numbered_piece_they_are_wearing_shows_its_number_where_they_are()
    {
        OwnsWithoutNumber(WORN_NUMBERED);

        var grain = NewGrain();

        await ((Grain)grain).OnActivateAsync(Ct);
        _fakes.Instances[(typeof(IPlayerGrain), (long)PLAYER)] = grain;

        await _clothing.BindFurnitureAsync(PLAYER, LIMITED_KIND, [WORN_NUMBERED], 7, 50, Ct);

        var update = LastUpdate();

        update.Figure.Should().Be(Figure(WORN_NUMBERED, WORN_ORDINARY));
        update.Collectibles.Should().BeEquivalentTo(Wearing((WORN_NUMBERED, 7, 50)));
    }

    [Fact]
    public async Task Numbered_clothing_taken_from_a_player_is_no_longer_shown()
    {
        Owns(WORN_NUMBERED, 7, 50);

        var grain = NewGrain();

        await ((Grain)grain).OnActivateAsync(Ct);
        _fakes.Instances[(typeof(IPlayerGrain), (long)PLAYER)] = grain;

        (await _clothing.RevokeAsync(PLAYER, [WORN_NUMBERED], Ct)).Should().Be(1);

        LastUpdate().Collectibles.Items.Should().BeEmpty();
    }

    [Fact]
    public void A_player_walking_into_a_room_is_shown_with_their_block()
    {
        var avatar = new RoomAvatarProvider(
            Options.Create(new BotConfig())
        ).CreateAvatarFromPlayerSnapshot(AVATAR, Summary(Wearing((WORN_NUMBERED, 7, 50))));

        avatar
            .GetSnapshot()
            .Should()
            .BeOfType<RoomPlayerAvatarSnapshot>()
            .Which.Collectibles.Should()
            .BeEquivalentTo(Wearing((WORN_NUMBERED, 7, 50)));
    }

    [Fact]
    public async Task The_user_change_a_room_sends_carries_the_new_block()
    {
        var room = new WiredRoom(8, 8);
        var avatar = room.Enter(AVATAR, 1, 1, playerId: PLAYER);
        var worn = Wearing((OWNED_NUMBERED_NOT_WORN, 3, 10));

        (
            await room
                .Harness.Module<RoomAvatarModule>()
                .UpdateAvatarWithPlayerAsync(Summary(worn), Ct)
        )
            .Should()
            .BeTrue();

        room.Harness.Fakes.Sent<UserChangeMessageComposer>(SendRoute.Direct)
            .Should()
            .ContainSingle()
            .Which.Collectibles.Should()
            .BeSameAs(worn, "their own session is told as index -1");
        room.Harness.Fakes.SentToRoom<UserChangeMessageComposer>()
            .Should()
            .ContainSingle()
            .Which.Collectibles.Should()
            .BeSameAs(worn);
        ((RoomPlayerAvatarSnapshot)avatar.GetSnapshot())
            .Collectibles.Should()
            .BeSameAs(worn, "whoever walks in next is sent them with it");
    }

    private IPlayerGrain NewGrain()
    {
        var grain = GrainHarness.Create<PlayerGrain>(_fakes, _db, PLAYER);

        // With no figure data taken in, a player wears what they ask for.
        _fakes.Handlers["FitAsync"] = call => Task.FromResult((string)call.Args[1]!);
        GrainHarness.Replace(grain, _fakes.Create<IPlayerFigurePolicy>());
        GrainHarness.Replace<IPlayerClothingService>(grain, _clothing);

        return grain;
    }

    /// <summary>The summary the presence was last handed for whoever sees the player.</summary>
    private PlayerSummarySnapshot LastUpdate() =>
        (PlayerSummarySnapshot)
            _fakes.Log.Of(nameof(IPlayerPresenceGrain.OnPlayerUpdatedAsync)).Last().Args[0]!;

    private void Owns(int setId, int serialNumber, int seriesSize) =>
        _db.Insert(
            new PlayerFigureSetEntity
            {
                Id = setId,
                PlayerEntityId = PLAYER,
                SetId = setId,
                SerialNumber = serialNumber,
                SeriesSize = seriesSize,
            }
        );

    /// <summary>A row as every row was before the numbers: the player and the set.</summary>
    private void OwnsWithoutNumber(int setId) =>
        _db.Insert(
            new PlayerFigureSetEntity
            {
                Id = setId,
                PlayerEntityId = PLAYER,
                SetId = setId,
            }
        );

    private async Task<List<(int SetId, int SerialNumber, int SeriesSize)>> RowsAsync()
    {
        await using var db = await _db.CreateDbContextAsync(Ct);

        return
        [
            .. (
                await db
                    .PlayerFigureSets.AsNoTracking()
                    .Where(x => x.PlayerEntityId == PLAYER)
                    .OrderBy(x => x.Id)
                    .ToListAsync(Ct)
            ).Select(x => (x.SetId, x.SerialNumber, x.SeriesSize)),
        ];
    }

    private static string Figure(int chest, int legs) => $"hd-180-1.ch-{chest}-66.lg-{legs}-82";

    private static AvatarCollectiblesSnapshot Wearing(
        params (int SetId, int SerialNumber, int SeriesSize)[] pieces
    ) =>
        new()
        {
            Items =
            [
                .. pieces.Select(x => new AvatarCollectibleSnapshot
                {
                    FigureSetId = x.SetId,
                    SerialNumber = x.SerialNumber,
                    SeriesSize = x.SeriesSize,
                }),
            ],
        };

    private static PlayerSummarySnapshot Summary(AvatarCollectiblesSnapshot collectibles) =>
        new()
        {
            PlayerId = PLAYER,
            Name = "collector",
            Motto = "",
            Figure = Figure(OWNED_NUMBERED_NOT_WORN, WORN_ORDINARY),
            Gender = AvatarGenderType.Male,
            AchievementScore = 0,
            BadgesRank = 0,
            IsOnline = true,
            CreatedAt = new DateTime(2025, 3, 4, 5, 6, 0, DateTimeKind.Utc),
            LastUpdated = new DateTime(2026, 9, 30, 8, 0, 0, DateTimeKind.Utc),
            RespectPoints = 0,
            RespectsLeft = 0,
            PetRespectsLeft = 0,
            RespectReplenishesLeft = 0,
            Collectibles = collectibles,
        };

    private static FurnitureDefinitionEntity ClothingFurni(int id, string name) =>
        new()
        {
            Id = id,
            SpriteId = id,
            Name = name,
            ProductType = ProductType.Floor,
            FurniCategory = FurnitureCategory.FigurePurchasableSet,
            Logic = "default_floor",
            Width = 1,
            Length = 1,
            StackHeight = 1,
            CanStack = false,
            CanWalk = false,
            CanSit = false,
            CanLay = false,
            CanRecycle = false,
            CanTrade = false,
            CanGroup = false,
            CanSell = false,
        };
}
