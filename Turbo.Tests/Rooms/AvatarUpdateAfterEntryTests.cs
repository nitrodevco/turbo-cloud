using FluentAssertions;
using Turbo.Primitives.Action;
using Turbo.Primitives.Bots.Snapshots;
using Turbo.Primitives.Messages.Outgoing.Room.Engine;
using Turbo.Primitives.Players;
using Turbo.Primitives.Players.Snapshots;
using Turbo.Primitives.Players.Snapshots.Permissions;
using Turbo.Primitives.Rooms;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Object.Logic.Avatars;
using Turbo.Primitives.Rooms.Snapshots;
using Turbo.Primitives.Rooms.Snapshots.Avatars;
using Turbo.Rooms.Object.Avatars.Bot;
using Turbo.Rooms.Object.Avatars.Player;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// What an avatar did since the last avatar tick reaches everyone in the room on the next one,
/// whoever reads the room in between. An entry, a watcher or a Users packet took the change with
/// it: someone who sat down as another walked in stood for everyone already there.
/// </summary>
public sealed class AvatarUpdateAfterEntryTests
{
    private const int SITTER = 1;
    private const int VISITOR = 42;
    private const int BOT = 77;

    private readonly WiredRoom _room = new(8, 8);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public AvatarUpdateAfterEntryTests()
    {
        var fakes = _room.Harness.Fakes;

        fakes.Handlers["GetResolvedAsync"] = _ =>
            Task.FromResult(ResolvedPermissionsSnapshot.EMPTY);
        fakes.Handlers["LoadBotsByRoomIdAsync"] = _ =>
            Task.FromResult<IReadOnlyList<BotSnapshot>>([]);
        fakes.Handlers["CreateAvatarFromPlayerSnapshot"] = call => new RoomPlayerAvatar
        {
            ObjectId = (RoomObjectId)call.Args[0]!,
            PlayerId = ((PlayerSummarySnapshot)call.Args[1]!).PlayerId,
        };
    }

    public static TheoryData<string> Readers => ["the entry's room", "an entry", "a watcher"];

    [Theory]
    [MemberData(nameof(Readers))]
    public async Task Someone_sitting_down_is_seen_sitting_when_the_room_is_read_before_the_tick(
        string reader
    )
    {
        _room.Enter(SITTER, 3, 3);
        await SettleAsync();

        await SitAsync(SITTER);
        await ReadAsync(reader);

        (await TickAsync())
            .Should()
            .ContainSingle(x => x.ObjectId == SITTER)
            .Which.Status.Should()
            .Contain("sit");
    }

    [Fact]
    public async Task A_sign_held_up_as_someone_enters_is_shown_and_then_put_down()
    {
        var holder = _room.Enter(SITTER, 3, 3);
        await SettleAsync();

        holder.AddStatus(AvatarStatusType.Sign, "7");
        await ReadAsync("an entry");

        (await TickAsync()).Single(x => x.ObjectId == SITTER).Status.Should().Contain("sign");
        (await TickAsync()).Single(x => x.ObjectId == SITTER).Status.Should().NotContain("sign");
        (await TickAsync()).Should().NotContain(x => x.ObjectId == SITTER);
    }

    [Fact]
    public async Task The_player_who_entered_is_not_told_of_again_by_the_tick()
    {
        _room.Enter(SITTER, 3, 3);
        await SettleAsync();

        await ReadAsync("an entry");

        (await TickAsync()).Should().NotContain(x => x.WebId == VISITOR);
    }

    // The Users that gives a renamed bot its name draws it anew, standing: it has no status.
    [Fact]
    public async Task A_sitting_bot_still_sits_after_it_is_renamed()
    {
        AddBot();
        await SettleAsync();
        await SitAsync(BOT);
        await TickAsync();

        (
            await _room.Harness.Room.StaffUpdateBotAsync(
                BOT,
                new BotStaffEditSnapshot
                {
                    Name = "Grace",
                    Motto = string.Empty,
                    Figure = string.Empty,
                    Gender = AvatarGenderType.Male,
                    ChatText = string.Empty,
                    AutoChat = false,
                    ChatDelaySeconds = 10,
                    MixSentences = false,
                    FreeRoam = false,
                    Dance = AvatarDanceType.None,
                },
                Ct
            )
        )
            .Should()
            .BeTrue();

        (await TickAsync())
            .Should()
            .ContainSingle(x => x.ObjectId == BOT)
            .Which.Status.Should()
            .Contain("sit");
    }

    private Task SitAsync(int objectId) =>
        _room.Harness.Room.AvatarModule.SetAvatarPostureAsync(objectId, AvatarPostureType.Sit, Ct);

    private Task ReadAsync(string reader) =>
        reader switch
        {
            "the entry's room" => _room.Harness.Room.GetEntryViewAsync((PlayerId)VISITOR, Ct),
            "a watcher" => _room.Harness.Room.GetWatchViewAsync((PlayerId)VISITOR, Ct),
            _ => EnterAsync(),
        };

    private async Task EnterAsync()
    {
        await _room.Harness.Room.GetEntryViewAsync((PlayerId)VISITOR, Ct);
        await _room.Harness.Room.CreateAvatarFromPlayerAsync(
            ActionContext.CreateForPlayer((PlayerId)VISITOR, (RoomId)1),
            new PlayerSummarySnapshot
            {
                PlayerId = (PlayerId)VISITOR,
                Name = "visitor",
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
            },
            new RoomEntrySnapshot { Method = RoomEntryMethodType.Default, TeleportId = 0 },
            Ct
        );
    }

    private void AddBot()
    {
        var bot = new RoomBotAvatar
        {
            ObjectId = BOT,
            BotId = BOT,
            OwnerId = 1,
            OwnerName = "owner",
            RoomId = 1,
            Skills = [],
        };

        bot.SetName("Ada");
        bot.SetPosition(1, 1);
        bot.SetLogic(_room.Harness.Fakes.Create<IRoomBotLogic>(BOT));
        _room.Harness.State.AvatarsByObjectId[BOT] = bot;
        _room.Harness.State.AvatarsByBotId[BOT] = BOT;
        _room.Harness.State.Bots.Add(bot);
        _room.Map.AddAvatar(bot, false);
    }

    /// <summary>Lets the ticks say everything there was to say before the test.</summary>
    private async Task SettleAsync()
    {
        await TickAsync();
        await TickAsync();
    }

    /// <summary>One avatar tick; who it told the room of.</summary>
    private async Task<IReadOnlyList<RoomAvatarSnapshot>> TickAsync()
    {
        var before = Told().Count;

        _room.Harness.Clock.AdvanceMs(500);
        await _room.Harness.Room.AvatarTickSystem.ProcessAvatarsAsync(_room.Harness.NowMs(), Ct);

        return Told()[before..];
    }

    private List<RoomAvatarSnapshot> Told() =>
        [
            .. _room
                .Harness.Fakes.RoomPublishes()
                .SelectMany(x => x.Composers)
                .OfType<UserUpdateMessageComposer>()
                .SelectMany(x => x.Avatars),
        ];
}
