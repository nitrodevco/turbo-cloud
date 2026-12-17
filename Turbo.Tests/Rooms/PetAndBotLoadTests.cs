using FluentAssertions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Turbo.Primitives.Bots.Snapshots;
using Turbo.Primitives.Pets.Snapshots;
using Turbo.Primitives.Players.Snapshots;
using Turbo.Primitives.Rooms;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Events;
using Turbo.Primitives.Rooms.Events.RoomObject;
using Turbo.Primitives.Rooms.Grains;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Object.Avatars;
using Turbo.Primitives.Rooms.Providers;
using Turbo.Rooms.Configuration;
using Turbo.Rooms.Grains.Modules;
using Turbo.Rooms.Providers;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// A room holds each of its pets and bots once, however often it took to load them. One that could
/// not be loaded stopped the load there, and every later entry added the ones before it again,
/// under new room indexes, and stopped at the same one: copies piled up and nobody could enter.
/// </summary>
public sealed class PetAndBotLoadTests
{
    private const int FIRST = 1;
    private const int MIDDLE = 2;
    private const int LAST = 3;

    /// <summary>The room's owner, and the pets' and bots'.</summary>
    private const int OWNER = 1;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly WiredRoom _room = new(8, 8);
    private readonly CapturingLogger<IRoomGrain> _log = new();
    private readonly Avatars _avatars = new();

    private IReadOnlyList<PetSnapshot> _pets = [];
    private IReadOnlyList<BotSnapshot> _bots = [];

    private RoomPetModule Pets => _room.Harness.Module<RoomPetModule>();

    private RoomBotModule Bots => _room.Harness.Module<RoomBotModule>();

    public PetAndBotLoadTests()
    {
        _room.Harness.Room.UseLogger(_log);
        _room.Harness.Room.UseAvatarProvider(_avatars);
        _room.Harness.Fakes.Handlers["LoadPetsByRoomIdAsync"] = _ => Task.FromResult(_pets);
        _room.Harness.Fakes.Handlers["LoadBotsByRoomIdAsync"] = _ => Task.FromResult(_bots);
    }

    public enum Kind
    {
        Pet,
        Bot,
    }

    [Theory]
    [InlineData(Kind.Pet)]
    [InlineData(Kind.Bot)]
    public async Task One_that_fails_to_load_is_left_out_and_the_room_loads_without_it(Kind kind)
    {
        Reads(kind, (FIRST, 1, 1), (MIDDLE, 2, 2), (LAST, 3, 3));
        _avatars.Failing = MIDDLE;

        await LoadAsync(kind, Ct);

        Standing().Should().Equal($"{FIRST}@1,1", $"{LAST}@3,3");
        _log.AtLeast(LogLevel.Error)
            .Should()
            .ContainSingle()
            .Which.Message.Should()
            .Contain($"{kind} {MIDDLE} ");

        // Entered again: they are loaded, and none is added twice.
        await LoadAsync(kind, Ct);

        Standing().Should().Equal($"{FIRST}@1,1", $"{LAST}@3,3");
    }

    [Theory]
    [InlineData(Kind.Pet)]
    [InlineData(Kind.Bot)]
    public async Task A_load_that_is_cut_short_is_taken_up_where_it_stopped(Kind kind)
    {
        using var gaveUp = new CancellationTokenSource();
        var heard = new Listener(nth: 2, gaveUp);
        using var listening = _room.Harness.EventListeners.Register([heard]);
        Reads(kind, (FIRST, 1, 1), (MIDDLE, 2, 2), (LAST, 3, 3));

        var cutShort = () => LoadAsync(kind, gaveUp.Token);

        await cutShort.Should().ThrowAsync<OperationCanceledException>();
        Standing().Should().Equal($"{FIRST}@1,1");
        _room.Harness.State.AvatarsByObjectId.Should().ContainSingle("the second never got in");
        heard
            .Events.Should()
            .Equal(
                [
                    nameof(RoomObjectAttatchedEvent),
                    nameof(RoomObjectAttatchedEvent),
                    nameof(RoomObjectDetatchedEvent),
                ],
                "who was told that it came is told that it went"
            );
        var first = _room.Harness.State.AvatarsByObjectId.Values.Single();

        await LoadAsync(kind, Ct);

        Standing().Should().Equal($"{FIRST}@1,1", $"{MIDDLE}@2,2", $"{LAST}@3,3");
        _room.Harness.State.AvatarsByObjectId.Values.Should().HaveCount(3).And.Contain(first);
        _log.AtLeast(LogLevel.Error).Should().BeEmpty();
    }

    // A floor plan made smaller takes the tile away from under the row.
    [Theory]
    [InlineData(Kind.Pet)]
    [InlineData(Kind.Bot)]
    public async Task One_whose_tile_is_gone_stands_on_a_free_one(Kind kind)
    {
        Reads(kind, (FIRST, 50, 50));

        await LoadAsync(kind, Ct);

        var avatar = _room.Harness.State.AvatarsByObjectId.Values.Should().ContainSingle().Subject;

        _room.Map.InBounds(avatar.X, avatar.Y).Should().BeTrue();
        _room
            .Harness.State.TileAvatarStacks[_room.Map.ToIdx(avatar.X, avatar.Y)]
            .Should()
            .Equal(avatar.ObjectId);
        _log.AtLeast(LogLevel.Warning).Should().BeEmpty();
    }

    [Fact]
    public async Task A_bot_is_in_the_room_once_when_the_room_could_not_be_told_that_it_dances()
    {
        Reads(Kind.Bot, (FIRST, 1, 1));
        _bots = [.. _bots.Select(x => x with { DanceType = AvatarDanceType.Dance })];
        _room.Harness.Fakes.Handlers["OnNextAsync"] = _ =>
            Task.FromException(new InvalidOperationException("the stream is down"));

        await LoadAsync(Kind.Bot, Ct);
        await LoadAsync(Kind.Bot, Ct);

        Standing().Should().Equal($"{FIRST}@1,1");
        _log.AtLeast(LogLevel.Error)
            .Should()
            .NotContain(x => x.Message.Contains("left out", StringComparison.Ordinal));
    }

    // The inventory has let go of it by the time the room fails to take it.
    [Theory]
    [InlineData(Kind.Pet)]
    [InlineData(Kind.Bot)]
    public async Task One_that_fails_as_it_is_placed_goes_back_to_its_owner(Kind kind)
    {
        using var gaveUp = new CancellationTokenSource();
        using var listening = _room.Harness.EventListeners.Register([new Listener(nth: 1, gaveUp)]);
        var owner = _room.ContextFor(_room.Enter(50, 6, 6, playerId: OWNER));
        _room.Harness.Fakes.Handlers["TryCheckOutPetAsync"] = _ =>
            Task.FromResult<PetSnapshot?>(RoomWalks.PetAt(0, 0) with { Id = FIRST });
        _room.Harness.Fakes.Handlers["TryCheckOutBotAsync"] = _ =>
            Task.FromResult<BotSnapshot?>(BotAt(FIRST, 0, 0));
        _room.Harness.Fakes.Handlers["ReturnPetAsync"] = _ => Task.FromResult(true);
        _room.Harness.Fakes.Handlers["ReturnBotAsync"] = _ => Task.FromResult(true);

        var place = () =>
            kind == Kind.Pet
                ? Pets.PlacePetAsync(owner, FIRST, 2, 2, gaveUp.Token)
                : Bots.PlaceBotAsync(owner, FIRST, 2, 2, gaveUp.Token);

        await place.Should().ThrowAsync<OperationCanceledException>();

        Standing().Should().BeEmpty();
        _room
            .Harness.Fakes.Log.Of(kind == Kind.Pet ? "ReturnPetAsync" : "ReturnBotAsync")
            .Should()
            .ContainSingle();
    }

    /// <summary>The room's rows of the kind, which each load reads.</summary>
    private void Reads(Kind kind, params (int Id, int X, int Y)[] rows)
    {
        if (kind == Kind.Pet)
            _pets = [.. rows.Select(x => RoomWalks.PetAt(x.X, x.Y) with { Id = x.Id })];
        else
            _bots = [.. rows.Select(x => BotAt(x.Id, x.X, x.Y))];
    }

    private Task LoadAsync(Kind kind, CancellationToken ct) =>
        kind == Kind.Pet ? Pets.EnsurePetsLoadedAsync(ct) : Bots.EnsureBotsLoadedAsync(ct);

    /// <summary>The pets and bots the room has on its tiles, as <c>id@x,y</c>.</summary>
    private string[] Standing() =>
        [
            .. _room
                .Harness.State.TileAvatarStacks.SelectMany(x => x)
                .Select(x => _room.Harness.State.AvatarsByObjectId[x])
                .Where(x => x is not IRoomPlayer)
                .Select(x => $"{IdOf(x)}@{x.X},{x.Y}"),
        ];

    private static int IdOf(IRoomAvatar avatar) =>
        avatar switch
        {
            IRoomPet pet => pet.PetId,
            IRoomBot bot => bot.BotId,
            _ => throw new InvalidOperationException("Only pets and bots are loaded."),
        };

    private static BotSnapshot BotAt(int id, int x, int y) =>
        new()
        {
            Id = id,
            OwnerId = OWNER,
            OwnerName = "owner",
            RoomId = 1,
            Name = "bot",
            Motto = string.Empty,
            Figure = "hd-180-1",
            Gender = AvatarGenderType.Male,
            X = x,
            Y = y,
            Z = 0,
            Rotation = Rotation.South,
            FreeRoam = false,
            ChatText = string.Empty,
            AutoChat = false,
            ChatDelaySeconds = 10,
            MixSentences = false,
            DanceType = AvatarDanceType.None,
        };

    /// <summary>The room's own avatars, but none can be made of the pet or bot that fails.</summary>
    private sealed class Avatars : IRoomAvatarProvider
    {
        private readonly RoomAvatarProvider _real = new(Options.Create(new BotConfig()));

        public int? Failing { get; set; }

        public IRoomPlayer CreateAvatarFromPlayerSnapshot(
            RoomObjectId objectId,
            PlayerSummarySnapshot snapshot
        ) => _real.CreateAvatarFromPlayerSnapshot(objectId, snapshot);

        public IRoomPet CreateAvatarFromPetSnapshot(RoomObjectId objectId, PetSnapshot snapshot) =>
            snapshot.Id == Failing
                ? throw new InvalidOperationException("no pet of this row")
                : _real.CreateAvatarFromPetSnapshot(objectId, snapshot);

        public IRoomBot CreateAvatarFromBotSnapshot(RoomObjectId objectId, BotSnapshot snapshot) =>
            snapshot.Id == Failing
                ? throw new InvalidOperationException("no bot of this row")
                : _real.CreateAvatarFromBotSnapshot(objectId, snapshot);
    }

    /// <summary>Hears avatars come and go, and gives up as the nth comes.</summary>
    private sealed class Listener(int nth, CancellationTokenSource gaveUp) : IRoomEventListener
    {
        public List<string> Events { get; } = [];

        public async Task OnRoomEventAsync(RoomEvent evt, CancellationToken ct)
        {
            if (evt is not (RoomObjectAttatchedEvent or RoomObjectDetatchedEvent))
                return;

            Events.Add(evt.GetType().Name);

            if (evt is RoomObjectAttatchedEvent && Events.Count == nth)
            {
                await gaveUp.CancelAsync();
                ct.ThrowIfCancellationRequested();
            }
        }
    }
}
