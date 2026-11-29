using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Turbo.Database.Entities.Furniture;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture;
using Turbo.Primitives.Furniture.ExtraData;
using Turbo.Primitives.Furniture.Interactions;
using Turbo.Primitives.Inventory.Grains;
using Turbo.Primitives.Rooms.Grains;
using Turbo.Primitives.Rooms.Object;
using Turbo.Rooms.Configuration;
using Turbo.Rooms.Grains.Systems;
using Turbo.Rooms.Object.Logic.Furniture.Floor;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// A relink (client build 116, header 7710) of two teleporters whose former partner is not in
/// the room: it stands in another room, loaded or not, or lies in an inventory. The relink goes
/// ahead, and the former partner is released where it is kept, by its own room or its owner's
/// inventory, which the relinking room tells and never waits on: it leads nowhere afterwards,
/// and still does once that room is next loaded or the item next placed. The relink used to be
/// refused, and the client shows no reason for a refusal.
/// </summary>
public sealed class TeleportRelinkFarPartnerTests : IDisposable
{
    private const int OWNER = 1;
    private const int SOMEONE_ELSE = 2;
    private const int A = 90;
    private const int B = 92;
    private const int FAR = 999;
    private const int THIRD = 777;
    private const int CHEST = 500;
    private const int FAR_ROOM = 2;
    private const int TELE_KIND = 40;
    private const int FAR_AVATAR = 5;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly FurnitureWorld _world = new();
    private readonly WiredRoom _room = new(10, 10, avatarContexts: true);

    public TeleportRelinkFarPartnerTests()
    {
        _world.AddPlayer(OWNER, "owner");
        _world.AddPlayer(SOMEONE_ELSE, "someone-else");
        _world.AddDefinition(TELE_KIND, "teleport_door", TeleportFurniture.LOGIC_NAME);
        _world.AddRoom(FAR_ROOM, SOMEONE_ELSE);

        // Where a former partner is kept is read from its row.
        _room.Harness.Room.UseDatabase(_world.Db);
    }

    public void Dispose() => _world.Dispose();

    [Fact]
    public async Task The_room_a_former_partner_stands_in_is_told_to_release_it_and_not_waited_on()
    {
        FarRow(FAR_ROOM, partner: A);
        AddTele(_room, A, 2, 2, partner: FAR);
        AddTele(_room, B, 6, 6);

        (await RelinkAsync()).Should().BeTrue("a partner elsewhere does not stand in the way");

        Partner(_room, A).Should().Be(B);
        Partner(_room, B).Should().Be(A);

        var told = _room
            .Harness.Fakes.Log.Of(nameof(IRoomGrain.InteractWithItemRemotelyAsync))
            .Should()
            .ContainSingle()
            .Subject;

        told.Key.Should().Be((long)FAR_ROOM);
        told.Args[0].Should().Be((RoomObjectId)FAR);
        told.Args[1].Should().Be(new ReleaseTeleportLinkInteraction { FormerPartnerId = A });
        _room
            .Harness.Fakes.Log.Of(nameof(IInventoryGrain.ReleaseTeleportLinkAsync))
            .Should()
            .BeEmpty();
    }

    [Fact]
    public async Task A_former_partner_in_a_loaded_room_leads_nowhere_afterwards()
    {
        FarRow(FAR_ROOM, partner: A);
        var far = FarRoomWith(partner: A);
        AddTele(_room, A, 2, 2, partner: FAR);
        AddTele(_room, B, 6, 6);

        (await RelinkAsync()).Should().BeTrue();

        Partner(_room, A).Should().Be(B);
        Partner(far, FAR).Should().Be(0, "it would lead to a teleporter that no longer leads back");
    }

    [Fact]
    public async Task A_former_partner_in_an_unloaded_room_is_released_by_that_room_and_stays_so()
    {
        FarRow(FAR_ROOM, partner: A);

        var loads = new RoomLoads(10, 10);

        loads.AddFloorItem(
            FAR,
            2,
            2,
            TeleportFurniture.LOGIC_NAME,
            totalStates: 3,
            extraData: LinkJson(A)
        );

        // As a call from another room finds it: its grain comes up, its furni not read yet.
        var far = Reach(loads.Activate());

        far.Harness.State.ItemsById.Should().BeEmpty();
        AddTele(_room, A, 2, 2, partner: FAR);
        AddTele(_room, B, 6, 6);

        (await RelinkAsync()).Should().BeTrue();

        Partner(far, FAR).Should().Be(0, "the room read its furni to release it");

        // Nobody came in: it unloads, writes what changed, and is loaded again one day.
        await loads.UnloadAsync(Ct);

        LinkOf(loads.ExtraDataOf(FAR)).Should().Be(0, "the release is written with the room");
        Partner(await loads.LoadAsync(Ct), FAR).Should().Be(0);
    }

    [Fact]
    public async Task A_former_partner_in_an_inventory_is_released_there_whoever_owns_it()
    {
        FarRow(roomId: null, partner: A, owner: SOMEONE_ELSE);

        // Not loaded: the inventory reads its furni when it is first asked.
        var inventory = await _world.NewInventoryAsync(SOMEONE_ELSE, Ct);

        _room.Harness.Fakes.Instances[(typeof(IInventoryGrain), (long)SOMEONE_ELSE)] = inventory;
        AddTele(_room, A, 2, 2, partner: FAR);
        AddTele(_room, B, 6, 6);

        (await RelinkAsync()).Should().BeTrue();

        Partner(_room, A).Should().Be(B);
        Partner(_room, B).Should().Be(A);
        LinkOf(_world.Row(FAR).ExtraData)
            .Should()
            .Be(0, "its row is what it is placed from, by this inventory or the next");
        LinkOf((await inventory.GetAllItemSnapshotsAsync(Ct)).Single().ExtraData).Should().Be(0);
        _room
            .Harness.Fakes.Log.Of(nameof(IRoomGrain.InteractWithItemRemotelyAsync))
            .Should()
            .BeEmpty();
    }

    [Fact]
    public async Task A_former_partner_pointed_elsewhere_since_is_left_alone_in_its_room()
    {
        FarRow(FAR_ROOM, partner: THIRD);
        var far = FarRoomWith(partner: THIRD);
        AddTele(_room, A, 2, 2, partner: FAR);
        AddTele(_room, B, 6, 6);

        (await RelinkAsync()).Should().BeTrue();

        Partner(far, FAR).Should().Be(THIRD, "only its room knows whom it names by now");
    }

    [Fact]
    public async Task A_former_partner_pointed_elsewhere_since_is_left_alone_in_its_inventory()
    {
        FarRow(roomId: null, partner: THIRD);
        var inventory = await _world.NewInventoryAsync(OWNER, Ct);
        var before = _world.Row(FAR).ExtraData;

        (await inventory.ReleaseTeleportLinkAsync(FAR, A, Ct)).Should().BeFalse();
        (await inventory.ReleaseTeleportLinkAsync(THIRD, A, Ct))
            .Should()
            .BeFalse("no such teleporter is held here");

        _world.Row(FAR).ExtraData.Should().Be(before);
    }

    // A trip in progress is not broken, and the relink is not held up by a teleporter the room
    // cannot see: the far half lets go the moment it lets its player go.
    [Fact]
    public async Task A_former_partner_in_use_in_its_room_lets_go_once_its_player_is_out()
    {
        FarRow(FAR_ROOM, partner: A);
        var far = FarRoomWith(partner: A);

        far.Harness.Room.UseRoomConfig(new RoomConfig { AvatarTickMs = 1 });

        var traveller = far.Enter(FAR_AVATAR, 2, 2);

        await Logic(far, FAR).ReceiveArrivalAsync(traveller, Ct);
        AddTele(_room, A, 2, 2, partner: FAR);
        AddTele(_room, B, 6, 6);

        (await RelinkAsync()).Should().BeTrue();

        traveller.IsTeleporting.Should().BeTrue();
        Partner(far, FAR).Should().Be(A, "it still holds the player who came through");

        var now = 0L;

        for (var round = 0; round < 60 && traveller.IsTeleporting; round++)
        {
            now += 10_000;
            await far.Harness.Room.AvatarTickSystem.ProcessAvatarsAsync(now, Ct);
            far.Clock.Advance(TeleportStates.STEP_DURATION);
            await far.Harness.Module<RoomTimerSystem>().ProcessTimersAsync(far.Harness.NowMs(), Ct);
        }

        traveller.IsTeleporting.Should().BeFalse("they walked out as on any arrival");
        Partner(far, FAR).Should().Be(0);
    }

    [Fact]
    public async Task A_former_partner_no_longer_in_the_room_that_is_asked_changes_nothing()
    {
        var far = FarRoomWith(partner: A);

        (
            await far.Harness.Room.InteractWithItemRemotelyAsync(
                THIRD,
                new ReleaseTeleportLinkInteraction { FormerPartnerId = A },
                Ct
            )
        )
            .Should()
            .BeFalse("it was picked up since the other room looked");

        Partner(far, FAR).Should().Be(A);
    }

    // In a wired chest or a present it is in no room and no inventory: nothing owns its data in
    // a way that can release it, so the pair is kept rather than left half undone.
    [Fact]
    public async Task A_former_partner_kept_inside_another_furni_still_refuses_the_relink()
    {
        _world.AddFurni(CHEST, SOMEONE_ELSE, TELE_KIND, roomId: null);
        FarRow(roomId: null, partner: A, owner: SOMEONE_ELSE, chest: CHEST);
        AddTele(_room, A, 2, 2, partner: FAR);
        AddTele(_room, B, 6, 6);

        (await RelinkAsync()).Should().BeFalse();

        Partner(_room, A).Should().Be(FAR);
        Partner(_room, B).Should().Be(0);
        _room
            .Harness.Fakes.Log.Of(nameof(IInventoryGrain.ReleaseTeleportLinkAsync))
            .Should()
            .BeEmpty();
        _room
            .Harness.Fakes.Log.Of(nameof(IRoomGrain.InteractWithItemRemotelyAsync))
            .Should()
            .BeEmpty();
    }

    [Fact]
    public async Task Both_halves_former_partners_are_released_each_where_it_is()
    {
        const int B_FAR = 998;

        FarRow(FAR_ROOM, partner: A);
        _world.Db.Insert(
            new FurnitureEntity
            {
                Id = B_FAR,
                PlayerEntityId = OWNER,
                FurnitureDefinitionEntityId = TELE_KIND,
                RoomEntityId = null,
                ExtraData = LinkJson(B),
            }
        );

        var far = FarRoomWith(partner: A);
        var inventory = await _world.NewInventoryAsync(OWNER, Ct);

        _room.Harness.Fakes.Instances[(typeof(IInventoryGrain), (long)OWNER)] = inventory;
        AddTele(_room, A, 2, 2, partner: FAR);
        AddTele(_room, B, 6, 6, partner: B_FAR);

        (await RelinkAsync()).Should().BeTrue();

        Partner(far, FAR).Should().Be(0);
        LinkOf(_world.Row(B_FAR).ExtraData).Should().Be(0);
    }

    private Task<bool> RelinkAsync() =>
        _room.Harness.Room.InteractWithItemAsync(
            ActionContext.CreateForPlayer(OWNER, _room.Harness.Room.RoomId),
            A,
            new RelinkTeleportInteraction { TargetItemId = B },
            Ct
        );

    /// <summary>The row of the former partner: in a room, or in no room (an inventory, a chest).</summary>
    private void FarRow(int? roomId, int partner, int owner = OWNER, int? chest = null) =>
        _world.Db.Insert(
            new FurnitureEntity
            {
                Id = FAR,
                PlayerEntityId = owner,
                FurnitureDefinitionEntityId = TELE_KIND,
                RoomEntityId = roomId,
                ChestItemEntityId = chest,
                ExtraData = LinkJson(partner),
            }
        );

    /// <summary>The far room, loaded, with the former partner standing in it, as the room is reached.</summary>
    private WiredRoom FarRoomWith(int partner)
    {
        var far = new WiredRoom(10, 10, avatarContexts: true);

        AddTele(far, FAR, 2, 2, partner);

        return Reach(far);
    }

    /// <summary>
    /// The relinking room's calls to the far room arrive at this one, which keeps no pets or
    /// bots to read when it is asked to load.
    /// </summary>
    private WiredRoom Reach(WiredRoom far)
    {
        far.Harness.State.IsPetsLoaded = true;
        far.Harness.State.IsBotsLoaded = true;
        _room.Harness.Fakes.Instances[(typeof(IRoomGrain), (long)FAR_ROOM)] = far.Harness.Room;

        return far;
    }

    private static int Partner(WiredRoom room, int itemId) => Logic(room, itemId).PartnerItemId;

    private static FurnitureTeleportLogic Logic(WiredRoom room, int itemId) =>
        (FurnitureTeleportLogic)room.FloorItem(itemId).Logic;

    private static void AddTele(WiredRoom room, int id, int x, int y, int partner = 0)
    {
        var item = room.AddFloorItem(
            id,
            x,
            y,
            logicName: TeleportFurniture.LOGIC_NAME,
            canWalk: false,
            createLogic: (stuff, ctx) => new FurnitureTeleportLogic(stuff, ctx),
            totalStates: 3
        );

        item.SetOwnerId(OWNER);

        if (partner > 0)
            Logic(room, id).LinkTo(partner);
    }

    /// <summary>A teleporter's extra data naming <paramref name="partner"/>, as a room writes it.</summary>
    private static string LinkJson(int partner)
    {
        var item = WiredRoom.NewFloorItem(FAR, 0, 0, TeleportFurniture.LOGIC_NAME);

        item.ExtraData.UpdateSection(
            RoomLinkerData.SECTION,
            new RoomLinkerData { ItemId = partner }
        );

        return item.ExtraData.GetJsonString();
    }

    /// <summary>The item a teleporter's extra data names; 0 for none.</summary>
    private static int LinkOf(string? extraData)
    {
        var item = WiredRoom.NewFloorItem(
            FAR,
            0,
            0,
            TeleportFurniture.LOGIC_NAME,
            extraData: extraData
        );

        return FurnitureExtraDataSections
            .Read<RoomLinkerData>(item.ExtraData, RoomLinkerData.SECTION, NullLogger.Instance)
            ?.ItemId
            ?? 0;
    }
}
