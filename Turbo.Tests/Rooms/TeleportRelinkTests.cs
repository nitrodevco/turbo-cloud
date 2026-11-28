using FluentAssertions;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Furniture.Interactions;
using Turbo.Primitives.Messages.Incoming.Room.Furniture;
using Turbo.Primitives.Messages.Outgoing.Room.Furniture;
using Turbo.Primitives.Rooms.Grains;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Rooms.Object.Logic.Furniture.Floor;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// Client build 116's relink dialog: the owner of a teleporter pairs it with another of their
/// teleporters standing in the same room (header 7710 both ways). Each becomes the other's
/// partner, and a half that either was paired with before leads nowhere afterwards, rather than
/// to a teleporter that no longer leads back. A former partner standing in another room or lying
/// in an inventory is <see cref="TeleportRelinkFarPartnerTests"/>'.
/// </summary>
public sealed class TeleportRelinkTests
{
    private const int OWNER = 1;
    private const int STRANGER = 2;
    private const int A = 90;
    private const int A_OLD = 91;
    private const int B = 92;
    private const int B_OLD = 93;
    private const int ELSEWHERE = 999;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly WiredRoom _room = new(10, 10, avatarContexts: true);

    [Fact]
    public async Task The_owner_pairs_two_of_their_teleporters_with_each_other()
    {
        AddTele(A, 2, 2);
        AddTele(B, 6, 6);

        (await RelinkAsync(OWNER, A, B)).Should().BeTrue();

        Partner(A).Should().Be(B);
        Partner(B).Should().Be(A);
    }

    [Fact]
    public async Task The_halves_they_were_paired_with_before_lead_nowhere_afterwards()
    {
        AddTele(A, 2, 2, partner: A_OLD);
        AddTele(A_OLD, 2, 6, partner: A);
        AddTele(B, 6, 2, partner: B_OLD);
        AddTele(B_OLD, 6, 6, partner: B);

        (await RelinkAsync(OWNER, A, B)).Should().BeTrue();

        Partner(A).Should().Be(B);
        Partner(B).Should().Be(A);
        Partner(A_OLD).Should().Be(0, "it would lead to a teleporter that no longer leads back");
        Partner(B_OLD).Should().Be(0);
    }

    [Fact]
    public async Task A_former_partner_that_was_pointed_elsewhere_since_is_left_as_it_is()
    {
        AddTele(A, 2, 2, partner: A_OLD);
        AddTele(A_OLD, 2, 6, partner: B_OLD);
        AddTele(B, 6, 2);
        AddTele(B_OLD, 6, 6);

        (await RelinkAsync(OWNER, A, B)).Should().BeTrue();

        Partner(A_OLD).Should().Be(B_OLD);
    }

    [Fact]
    public async Task A_former_partner_that_no_longer_exists_does_not_stand_in_the_way()
    {
        _room.Harness.Room.UseDatabase(new InMemoryDb());
        AddTele(A, 2, 2, partner: ELSEWHERE);
        AddTele(B, 6, 6);

        (await RelinkAsync(OWNER, A, B)).Should().BeTrue();

        Partner(A).Should().Be(B);
        Partner(B).Should().Be(A);
    }

    [Theory]
    [InlineData(A)]
    [InlineData(B)]
    public async Task A_teleporter_that_is_not_the_players_is_not_relinked(int strangers)
    {
        AddTele(A, 2, 2, owner: strangers == A ? STRANGER : OWNER);
        AddTele(B, 6, 6, owner: strangers == B ? STRANGER : OWNER);

        (await RelinkAsync(OWNER, A, B)).Should().BeFalse();

        Partner(A).Should().Be(0);
        Partner(B).Should().Be(0);
    }

    [Fact]
    public async Task A_teleporter_is_not_paired_with_itself()
    {
        AddTele(A, 2, 2, partner: A_OLD);
        AddTele(A_OLD, 2, 6, partner: A);

        (await RelinkAsync(OWNER, A, A)).Should().BeFalse();

        Partner(A).Should().Be(A_OLD);
    }

    [Theory]
    [InlineData("default_floor")]
    [InlineData(TeleportFurniture.ROOM_LINKER_CLASSNAME)]
    public async Task Only_a_teleporter_is_paired_with_a_teleporter(string otherLogic)
    {
        AddTele(A, 2, 2);
        _room.AddFloorItem(
            B,
            6,
            6,
            logicName: otherLogic,
            createLogic: TeleportFurniture.IsRoomLinker(otherLogic)
                ? (stuff, ctx) => new FurnitureRoomLinkerLogic(stuff, ctx)
                : null
        );

        (await RelinkAsync(OWNER, A, B)).Should().BeFalse();
        (await RelinkAsync(OWNER, B, A)).Should().BeFalse();

        Partner(A).Should().Be(0);
    }

    [Fact]
    public async Task Both_teleporters_have_to_stand_in_the_room()
    {
        AddTele(A, 2, 2);

        (await RelinkAsync(OWNER, A, B)).Should().BeFalse("the other one is not here");
        (await RelinkAsync(OWNER, B, A)).Should().BeFalse("the first one is not here");

        Partner(A).Should().Be(0);
    }

    [Theory]
    [InlineData(A)]
    [InlineData(B)]
    [InlineData(A_OLD)]
    public async Task A_teleporter_holding_someone_is_not_relinked(int busy)
    {
        var avatar = _room.Enter(5, 8, 8);

        AddTele(A, 2, 2, partner: A_OLD);
        AddTele(A_OLD, 2, 6, partner: A);
        AddTele(B, 6, 6);

        await Logic(busy).ReceiveArrivalAsync(avatar, Ct);

        (await RelinkAsync(OWNER, A, B)).Should().BeFalse("a trip is in progress");

        Partner(A).Should().Be(A_OLD);
        Partner(A_OLD).Should().Be(A);
        Partner(B).Should().Be(0);
    }

    // Letting go is what the room of a relinked half asks of a former partner in another room
    // (IRoomGrain.InteractWithItemRemotelyAsync); no packet carries it, and nobody else may.
    [Fact]
    public async Task A_player_cannot_have_a_teleporter_let_go_of_its_partner()
    {
        AddTele(A, 2, 2, partner: A_OLD);
        AddTele(A_OLD, 2, 6, partner: A);

        (
            await _room.Harness.Room.InteractWithItemAsync(
                ActionContext.CreateForPlayer(OWNER, _room.Harness.Room.RoomId),
                A_OLD,
                new ReleaseTeleportLinkInteraction { FormerPartnerId = A },
                Ct
            )
        )
            .Should()
            .BeFalse();

        Partner(A_OLD).Should().Be(A);
    }

    [Fact]
    public void The_relink_packets_are_7710_both_ways()
    {
        PacketHarness.Incoming("RelinkTeleportMessageEvent").Should().Be(7710);
        PacketHarness.Outgoing("TeleportRelinkResultMessageComposer").Should().Be(7710);

        PacketHarness
            .Parse(7710, PacketHarness.Payload(w => w.Int(A).Int(B)))
            .Should()
            .Be(new RelinkTeleportMessage { SourceItemId = A, TargetItemId = B });

        var linked = PacketHarness.Encode(
            new TeleportRelinkResultMessageComposer { Result = TeleportRelinkResultType.Success }
        );

        linked.Header.Should().Be(7710);
        linked.PopShort().Should().Be(0, "the client reads zero as linked");
        linked.End.Should().BeTrue();

        var refused = PacketHarness.Encode(
            new TeleportRelinkResultMessageComposer { Result = TeleportRelinkResultType.Failed }
        );

        refused.PopShort().Should().Be(1);
        refused.End.Should().BeTrue();
    }

    [Theory]
    [InlineData(true, true, 0)]
    [InlineData(true, false, 1)]
    [InlineData(false, true, 1)]
    public async Task The_dialog_is_answered_whatever_came_of_it(
        bool inRoom,
        bool roomRelinks,
        short result
    )
    {
        const int ROOM = 77;
        var harness = new PacketHarness();

        harness.Fakes.Handlers[nameof(IRoomGrain.InteractWithItemAsync)] = _ =>
            Task.FromResult(roomRelinks);

        var replies = await harness.SendAsync(
            7710,
            PacketHarness.Payload(w => w.Int(A).Int(B)),
            OWNER,
            inRoom ? ROOM : -1
        );

        var asked = harness.Fakes.Log.Of(nameof(IRoomGrain.InteractWithItemAsync));

        if (inRoom)
            asked
                .Should()
                .ContainSingle()
                .Which.Args.Should()
                .Contain(new RelinkTeleportInteraction { TargetItemId = B })
                .And.Contain((RoomObjectId)A);
        else
            asked.Should().BeEmpty("there is no room to ask");

        var reply = replies.Should().ContainSingle().Subject;

        reply.Header.Should().Be(7710);
        reply.PopShort().Should().Be(result);
    }

    private Task<bool> RelinkAsync(int playerId, int sourceId, int targetId) =>
        _room.Harness.Room.InteractWithItemAsync(
            ActionContext.CreateForPlayer(playerId, _room.Harness.Room.RoomId),
            sourceId,
            new RelinkTeleportInteraction { TargetItemId = targetId },
            Ct
        );

    private int Partner(int itemId) => Logic(itemId).PartnerItemId;

    private FurnitureTeleportLogic Logic(int itemId) =>
        (FurnitureTeleportLogic)_room.FloorItem(itemId).Logic;

    private IRoomFloorItem AddTele(int id, int x, int y, int partner = 0, int owner = OWNER)
    {
        var item = _room.AddFloorItem(
            id,
            x,
            y,
            logicName: TeleportFurniture.LOGIC_NAME,
            canWalk: false,
            createLogic: (stuff, ctx) => new FurnitureTeleportLogic(stuff, ctx),
            totalStates: 3
        );

        item.SetOwnerId(owner);

        if (partner > 0)
            Logic(id).LinkTo(partner);

        return item;
    }
}
