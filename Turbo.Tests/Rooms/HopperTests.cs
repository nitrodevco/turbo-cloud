using System.Collections.Immutable;
using FluentAssertions;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture;
using Turbo.Primitives.Furniture.Interactions;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Furniture.Snapshots.StuffData;
using Turbo.Primitives.Inventory;
using Turbo.Primitives.Inventory.Grains;
using Turbo.Primitives.Inventory.Snapshots;
using Turbo.Primitives.Messages.Outgoing.Room.Engine;
using Turbo.Primitives.Messages.Outgoing.Room.Furniture;
using Turbo.Primitives.Players;
using Turbo.Primitives.Players.Snapshots;
using Turbo.Primitives.Rooms;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Grains;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Object.Avatars;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Snapshots;
using Turbo.Rooms.Configuration;
using Turbo.Rooms.Grains.Modules;
using Turbo.Rooms.Grains.Systems;
using Turbo.Rooms.Object.Avatars.Player;
using Turbo.Rooms.Object.Logic.Furniture.Floor;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// The HC Room Hopper (<c>vip_hopper</c>) and the Costume Hopper
/// (<c>hween12_costume_hopper</c>), as the client sees them: a player who does not meet the
/// requirement gets CustomUserNotification 2 or 1 and nothing else; one who does is walked in
/// (state 1), hops (2) while the hotel looks for a room, and is forwarded to the one it names,
/// arriving in the hopper there; with nowhere to go they are let back out. The room never waits
/// on the search: it tells <see cref="IHopperDestinationGrain"/> and the answer comes back to
/// the hopper.
/// </summary>
public sealed class HopperTests
{
    private const int HOPPER = 90;
    private const int VIP_HOPPER_DEFINITION = 4716;
    private const int COSTUME_HOPPER_DEFINITION = 4735;
    private const int AVATAR = 1;
    private const int PLAYER = 100 + AVATAR;
    private const int OTHER_AVATAR = 2;
    private const int OTHER_PLAYER = 100 + OTHER_AVATAR;
    private const int ROOM = 1;
    private const int FAR_ROOM = 7;
    private const int FAR_HOPPER = 700;
    private const int COSTUME = 108;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly WiredRoom _room = new(10, 10, avatarContexts: true);
    private long _now;

    public HopperTests()
    {
        _room.Harness.Room.UseRoomConfig(new RoomConfig { AvatarTickMs = 1 });
        // The answer arrives as a remote interaction, which makes sure the room is loaded: it
        // keeps no pets or bots to read.
        _room.Harness.State.IsPetsLoaded = true;
        _room.Harness.State.IsBotsLoaded = true;
    }

    [Fact]
    public async Task A_non_member_using_the_hc_hopper_is_told_why_and_nothing_else_happens()
    {
        AddClubHopper();
        var avatar = _room.Enter(AVATAR, 5, 2);

        await UseAsync(avatar);
        await RunAsync(10);

        Notifications().Should().Equal(CustomUserNotificationType.VipHopper);
        (avatar.X, avatar.Y).Should().Be((5, 2));
        avatar.IsTeleporting.Should().BeFalse();
        StatesShown().Should().BeEmpty();
        Searches().Should().BeEmpty();
    }

    [Theory]
    [InlineData(0, AvatarEffectSubTypes.COSTUME, false)]
    [InlineData(COSTUME, AvatarEffectSubTypes.EFFECT, false)]
    [InlineData(COSTUME, AvatarEffectSubTypes.COSTUME, true)]
    public async Task Only_a_player_wearing_a_costume_gets_into_the_costume_hopper(
        int wornEffect,
        int ownedSubType,
        bool getsIn
    )
    {
        AddCostumeHopper();
        var avatar = _room.Enter(AVATAR, 5, 2);
        avatar.SetEffect(wornEffect);
        OwnEffect(COSTUME, ownedSubType);

        await UseAsync(avatar);
        await RunAsync(20, () => Searches().Any());

        Notifications()
            .Should()
            .Equal(
                getsIn
                    ? Array.Empty<CustomUserNotificationType>()
                    : new[] { CustomUserNotificationType.CostumeHopper }
            );
        Searches().Should().HaveCount(getsIn ? 1 : 0);
        (avatar.X, avatar.Y).Should().Be(getsIn ? (5, 5) : (5, 2));
    }

    [Fact]
    public async Task A_member_hops_to_the_room_the_hotel_names_and_it_shuts_once_they_have_gone()
    {
        AddClubHopper();
        var avatar = _room.Enter(AVATAR, 5, 2);
        MakeMember(avatar);

        await UseAsync(avatar);
        await RunAsync(20, () => Searches().Any());

        (avatar.X, avatar.Y).Should().Be((5, 5));
        avatar.IsTeleporting.Should().BeTrue();
        StatesShown().Should().Equal("1", "2");
        Searches()
            .Single()
            .Args[..4]
            .Should()
            .Equal(VIP_HOPPER_DEFINITION, (RoomId)ROOM, (RoomObjectId)HOPPER, (PlayerId)PLAYER);

        (await AnswerAsync(FAR_ROOM, FAR_HOPPER)).Should().BeTrue();
        await RunAsync(20, () => Forwards().Any());

        var forward = Forwards().Single();
        Convert.ToInt32(forward.Key).Should().Be(PLAYER);
        forward.Args[0].Should().Be((RoomId)FAR_ROOM);
        forward
            .Args[1]
            .Should()
            .Be(
                new RoomEntrySnapshot
                {
                    Method = RoomEntryMethodType.RoomNetwork,
                    TeleportId = FAR_HOPPER,
                    SourceRoomId = ROOM,
                }
            );

        // The presence takes them out of this room once their client asks for the other one.
        await _room.Harness.Room.RemoveAvatarFromPlayerAsync(
            ActionContext.CreateForPlayer(PLAYER, ROOM),
            PLAYER,
            Ct
        );
        await RunAsync(10);

        StatesShown().Should().Equal("1", "2", "0");
    }

    [Fact]
    public async Task With_no_room_to_go_to_it_lets_them_back_out()
    {
        AddClubHopper();
        var avatar = _room.Enter(AVATAR, 5, 2);
        MakeMember(avatar);

        await UseAsync(avatar);
        await RunAsync(20, () => Searches().Any());
        (await AnswerAsync(roomId: null, itemId: 0)).Should().BeTrue();
        await RunAsync(20);

        StatesShown().Should().Equal("1", "2", "1", "0");
        (avatar.X, avatar.Y).Should().Be((5, 4));
        avatar.IsTeleporting.Should().BeFalse();
        Forwards().Should().BeEmpty();
    }

    [Fact]
    public async Task With_no_answer_in_time_it_lets_them_back_out_and_ignores_a_late_one()
    {
        AddClubHopper();
        var avatar = _room.Enter(AVATAR, 5, 2);
        MakeMember(avatar);

        await UseAsync(avatar);
        await RunAsync(20, () => Searches().Any());
        _room.Clock.AdvanceMs(new RoomConfig().TeleportForwardTimeoutMs + 1);
        await RunAsync(20);

        StatesShown().Should().Equal("1", "2", "1", "0");
        (avatar.X, avatar.Y).Should().Be((5, 4));
        (await AnswerAsync(FAR_ROOM, FAR_HOPPER)).Should().BeFalse();
        Forwards().Should().BeEmpty();
    }

    [Fact]
    public async Task Only_the_hotel_says_where_it_sends_a_player()
    {
        AddClubHopper();
        var avatar = _room.Enter(AVATAR, 5, 2);
        MakeMember(avatar);

        await UseAsync(avatar);
        await RunAsync(20, () => Searches().Any());

        (
            await _room.Harness.Room.InteractWithItemAsync(
                _room.ContextFor(avatar),
                HOPPER,
                new HopperDestinationInteraction
                {
                    PlayerId = PLAYER,
                    RoomId = FAR_ROOM,
                    ItemId = FAR_HOPPER,
                    SearchId = SearchIdOf(Searches().Single()),
                },
                Ct
            )
        )
            .Should()
            .BeFalse();
        await RunAsync(10);

        Forwards().Should().BeEmpty();
        StatesShown().Should().Equal("1", "2");
    }

    // Its asset draws idle (0) and lit (1) only: it is lit for the whole trip, and while it
    // hops nobody may walk onto it, as at any other furni of the kind.
    [Fact]
    public async Task The_costume_hopper_shows_its_last_state_for_the_hop_and_is_shut_to_walking()
    {
        AddCostumeHopper();
        var avatar = _room.Enter(AVATAR, 5, 2);
        avatar.SetEffect(COSTUME);
        OwnEffect(COSTUME, AvatarEffectSubTypes.COSTUME);

        await UseAsync(avatar);
        await RunAsync(20, () => Searches().Any());

        _room.TileFlags()[_room.Map.ToIdx(5, 5)].Has(RoomTileFlags.Walkable).Should().BeFalse();

        (await AnswerAsync(roomId: null, itemId: 0)).Should().BeTrue();
        await RunAsync(20);

        StatesShown().Should().Equal("1", "1", "1", "0");
    }

    [Fact]
    public async Task A_player_it_sent_arrives_inside_the_hopper_and_is_let_out()
    {
        AddClubHopper();
        _room.Harness.Fakes.Handlers["GetResolvedAsync"] = _ =>
            Task.FromResult(
                Turbo.Primitives.Players.Snapshots.Permissions.ResolvedPermissionsSnapshot.EMPTY
            );
        _room.Harness.Fakes.Handlers["CreateAvatarFromPlayerSnapshot"] =
            call => new RoomPlayerAvatar
            {
                ObjectId = (RoomObjectId)call.Args[0]!,
                PlayerId = ((PlayerSummarySnapshot)call.Args[1]!).PlayerId,
            };

        var player = await _room
            .Harness.Module<RoomAvatarModule>()
            .CreateAvatarFromPlayerAsync(
                ActionContext.CreateForPlayer((PlayerId)42, (RoomId)ROOM),
                Traveller(42),
                new RoomEntrySnapshot
                {
                    Method = RoomEntryMethodType.RoomNetwork,
                    TeleportId = HOPPER,
                    SourceRoomId = FAR_ROOM,
                },
                Ct
            );

        (player.X, player.Y).Should().Be((5, 5), "it starts inside the hopper, not at the door");
        player.IsTeleporting.Should().BeTrue();

        await RunAsync(20);

        (player.X, player.Y).Should().Be((5, 4));
        player.IsTeleporting.Should().BeFalse();
        StatesShown().Should().Equal("2", "1", "0");
    }

    // An answer that comes late for an earlier search, after the hopper gave up on it and the
    // player stepped in again, is not taken for the search under way.
    [Fact]
    public async Task A_late_answer_to_an_earlier_search_is_not_taken_for_the_next()
    {
        AddClubHopper();
        var avatar = _room.Enter(AVATAR, 5, 2);
        MakeMember(avatar);

        await UseAsync(avatar);
        await RunAsync(20, () => Searches().Any());
        var earlier = SearchIdOf(Searches().Single());
        _room.Clock.AdvanceMs(new RoomConfig().TeleportForwardTimeoutMs + 1);
        await RunAsync(20, () => !avatar.IsTeleporting);

        await UseAsync(avatar);
        await RunAsync(20, () => Searches().Count() == 2);

        (await AnswerAsync(FAR_ROOM, FAR_HOPPER, searchId: earlier)).Should().BeFalse();
        await RunAsync(5);
        Forwards().Should().BeEmpty();

        (await AnswerAsync(FAR_ROOM, FAR_HOPPER)).Should().BeTrue();
        await RunAsync(5, () => Forwards().Any());
        Forwards().Should().ContainSingle();
    }

    // A step that fails is logged by the room's timers; the player it held may walk again and
    // the hopper takes the next one, rather than both waiting until it is picked up.
    [Fact]
    public async Task A_step_that_fails_lets_the_player_go()
    {
        _room.AddFloorItem(
            HOPPER,
            5,
            5,
            FurnitureClubHopperLogic.LOGIC_NAME,
            definitionId: VIP_HOPPER_DEFINITION,
            canWalk: false,
            totalStates: 4,
            createLogic: (stuff, ctx) => new BrokenHopper(stuff, ctx)
        );
        var avatar = _room.Enter(AVATAR, 5, 2);
        MakeMember(avatar);

        await UseAsync(avatar);
        await RunAsync(20, () => (avatar.X, avatar.Y) == (5, 5) && !avatar.IsWalking);
        await RunAsync(2);

        avatar.IsTeleporting.Should().BeFalse();
        ((IRoomArrivalLogic)_room.FloorItem(HOPPER).Logic).CanReceiveArrival.Should().BeTrue();
    }

    // A hopper that holds someone takes nobody else, so it asks nothing about whoever else uses
    // it: the costume check would ask the player's effects in the room's turn for nothing.
    [Fact]
    public async Task A_busy_hopper_asks_nothing_of_another_player()
    {
        AddCostumeHopper();
        var inside = _room.Enter(AVATAR, 5, 2);
        inside.SetEffect(COSTUME);
        OwnEffect(COSTUME, AvatarEffectSubTypes.COSTUME);

        await UseAsync(inside);
        await RunAsync(20, () => Searches().Any());

        var asked = _room.Harness.Fakes.Log.Of(nameof(IPlayerEffectGrain.GetEffectsAsync)).Count();
        var other = _room.Enter(OTHER_AVATAR, 3, 3);
        other.SetEffect(COSTUME);

        await _room.Harness.Room.UseItemByIdAsync(_room.ContextFor(other), HOPPER, 0, Ct);

        _room
            .Harness.Fakes.Log.Of(nameof(IPlayerEffectGrain.GetEffectsAsync))
            .Should()
            .HaveCount(asked);
        _room
            .Harness.Fakes.SentToPlayer<CustomUserNotificationMessageComposer>(OTHER_PLAYER)
            .Should()
            .BeEmpty();
        other.IsWalking.Should().BeFalse();
    }

    /// <summary>A hopper whose step inside fails.</summary>
    private sealed class BrokenHopper(IStuffDataFactory stuff, IRoomFloorItemContext ctx)
        : FurnitureClubHopperLogic(stuff, ctx)
    {
        protected override Task OnInsideAsync(IRoomAvatar avatar, CancellationToken ct) =>
            throw new InvalidOperationException("the step inside fails");
    }

    private void AddClubHopper() =>
        _room.AddFloorItem(
            HOPPER,
            5,
            5,
            FurnitureClubHopperLogic.LOGIC_NAME,
            definitionId: VIP_HOPPER_DEFINITION,
            canWalk: false,
            totalStates: 4,
            createLogic: (stuff, ctx) => new FurnitureClubHopperLogic(stuff, ctx)
        );

    private void AddCostumeHopper() =>
        _room.AddFloorItem(
            HOPPER,
            5,
            5,
            FurnitureCostumeHopperLogic.LOGIC_NAME,
            definitionId: COSTUME_HOPPER_DEFINITION,
            canWalk: false,
            totalStates: 2,
            createLogic: (stuff, ctx) => new FurnitureCostumeHopperLogic(stuff, ctx)
        );

    private void MakeMember(RoomPlayerAvatar avatar) =>
        avatar.SetHabboClubExpiresAt(_room.Clock.GetUtcNow().UtcDateTime.AddDays(30));

    private Task<bool> UseAsync(RoomPlayerAvatar avatar) =>
        _room.Harness.Room.UseItemByIdAsync(_room.ContextFor(avatar), HOPPER, 0, Ct);

    /// <summary>
    /// What <see cref="IHopperDestinationGrain"/> tells the hopper, as the hotel: the answer to
    /// its latest search unless <paramref name="searchId"/> says which.
    /// </summary>
    private Task<bool> AnswerAsync(int? roomId, int itemId, int? searchId = null) =>
        _room.Harness.Room.InteractWithItemRemotelyAsync(
            HOPPER,
            new HopperDestinationInteraction
            {
                PlayerId = PLAYER,
                RoomId = roomId is { } id ? (RoomId)id : null,
                ItemId = itemId,
                SearchId = searchId ?? SearchIdOf(Searches().Last()),
            },
            Ct
        );

    private static int SearchIdOf(FakeCall search) => (int)search.Args[4]!;

    /// <summary>The effects grain says the player owns this effect, with this sub type.</summary>
    private void OwnEffect(int effectId, int subType) =>
        _room.Harness.Fakes.Handlers[nameof(IPlayerEffectGrain.GetEffectsAsync)] = _ =>
            Task.FromResult(
                ImmutableArray.Create(
                    new AvatarEffectSnapshot
                    {
                        Type = effectId,
                        SubType = subType,
                        Duration = 3600,
                        InactiveEffectsInInventory = 0,
                        SecondsLeftIfActive = 600,
                        IsPermanent = false,
                    }
                )
            );

    /// <summary>
    /// Avatar ticks, each with a teleport step of room time and the item timers it brings due,
    /// until <paramref name="until"/> holds.
    /// </summary>
    private async Task RunAsync(int ticks, Func<bool>? until = null)
    {
        for (var tick = 0; tick < ticks && until?.Invoke() != true; tick++)
        {
            _now += 10_000;
            await _room.Harness.Room.AvatarTickSystem.ProcessAvatarsAsync(_now, Ct);
            _room.Clock.Advance(TeleportStates.STEP_DURATION);
            await _room
                .Harness.Module<RoomTimerSystem>()
                .ProcessTimersAsync(_room.Harness.NowMs(), Ct);
        }
    }

    private IEnumerable<FakeCall> Searches() =>
        _room.Harness.Fakes.Log.Of(nameof(IHopperDestinationGrain.FindDestinationAsync));

    private IEnumerable<FakeCall> Forwards() => _room.Harness.Fakes.Log.Of("ForwardToRoomAsync");

    private IEnumerable<string> StatesShown() =>
        _room
            .Harness.Fakes.SentToRoom<ObjectDataUpdateMessageComposer>()
            .Where(x => x.ObjectId == HOPPER)
            .Select(x => ((LegacyStuffSnapshot)x.StuffData).Data);

    private IEnumerable<CustomUserNotificationType> Notifications() =>
        _room
            .Harness.Fakes.SentToPlayer<CustomUserNotificationMessageComposer>(PLAYER)
            .Select(x => x.Code);

    private static PlayerSummarySnapshot Traveller(int playerId) =>
        new()
        {
            PlayerId = (PlayerId)playerId,
            Name = "traveller",
            Motto = string.Empty,
            Figure = string.Empty,
            Gender = default,
            AchievementScore = 0,
            BadgesRank = 0,
            IsOnline = true,
            CreatedAt = DateTime.UtcNow,
            LastUpdated = DateTime.UtcNow,
            RespectPoints = 0,
            RespectsLeft = 0,
            PetRespectsLeft = 0,
            RespectReplenishesLeft = 0,
        };
}
