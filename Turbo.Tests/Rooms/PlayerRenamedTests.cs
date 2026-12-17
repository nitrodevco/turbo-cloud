using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Turbo.Database.Entities.Pets;
using Turbo.Inventory.Grains;
using Turbo.Inventory.Grains.Modules;
using Turbo.Primitives.Messages.Outgoing.Navigator;
using Turbo.Primitives.Pets.Providers;
using Turbo.Primitives.Pets.Snapshots;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Grains;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Object.Logic.Avatars;
using Turbo.Primitives.Rooms.Snapshots.Avatars;
using Turbo.Rooms.Object.Avatars.Bot;
using Turbo.Rooms.Object.Avatars.Pet;
using Turbo.Rooms.Object.Furniture.Floor;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// A paid name change (client build 116) renames a player everywhere their name is kept: a loaded
/// room's furni, pets and bots of theirs and the room itself when it is theirs, and their own
/// inventory's pets and bots, which go into rooms as they are.
/// </summary>
public sealed class PlayerRenamedTests : IDisposable
{
    // The room harness is room 1, owned by player 1.
    private const int OWNER = 1;
    private const int OTHER = 9;
    private const int PET = 70;
    private const int BOT = 71;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly FurnitureWorld _world = new();

    public void Dispose() => _world.Dispose();

    [Fact]
    public async Task A_loaded_room_renames_the_players_furni_pets_bots_and_itself()
    {
        var room = new WiredRoom(10, 10);
        var mine = room.AddFloorItem(500, 1, 1);
        var theirs = (RoomFloorItem)room.AddFloorItem(501, 2, 2);

        theirs.OwnerId = OTHER;
        theirs.OwnerName = "other";
        room.Harness.State.OwnerNamesById[OWNER] = "test";
        room.Harness.State.OwnerNamesById[OTHER] = "other";
        var pet = AddPet(room, OWNER);
        var bot = AddBot(room, OWNER);

        // Someone entered before: what the next one is shown is read afresh.
        pet.GetSnapshot();
        bot.GetSnapshot();

        await room.Harness.Room.OnPlayerRenamedAsync(OWNER, "Hutchy", Ct);

        mine.OwnerName.Should().Be("Hutchy");
        theirs.OwnerName.Should().Be("other");
        room.Harness.State.OwnerNamesById[OWNER].Should().Be("Hutchy", "whoever enters is sent it");
        room.Harness.State.OwnerNamesById[OTHER].Should().Be("other");
        pet.OwnerName.Should().Be("Hutchy");
        bot.OwnerName.Should().Be("Hutchy");
        pet.GetSnapshot()
            .Should()
            .BeOfType<RoomPetAvatarSnapshot>()
            .Which.OwnerName.Should()
            .Be("Hutchy");
        bot.GetSnapshot()
            .Should()
            .BeOfType<RoomRentableBotAvatarSnapshot>()
            .Which.OwnerName.Should()
            .Be("Hutchy");
        room.Harness.State.RoomSnapshot.OwnerName.Should().Be("Hutchy");
        room.Harness.Fakes.SentToRoom<RoomInfoUpdatedMessageComposer>().Should().ContainSingle();
        room.Harness.Fakes.Log.Of(nameof(IRoomDirectoryGrain.UpsertActiveRoomAsync))
            .Should()
            .ContainSingle("the navigator's live copy names the owner");
    }

    [Fact]
    public async Task A_room_that_is_not_the_players_keeps_its_owner_and_tells_nobody()
    {
        var room = new WiredRoom(10, 10);
        var before = room.Harness.State.RoomSnapshot;
        var theirs = (RoomFloorItem)room.AddFloorItem(501, 2, 2);

        theirs.OwnerId = OTHER;
        theirs.OwnerName = "other";

        await room.Harness.Room.OnPlayerRenamedAsync(OTHER, "Otherly", Ct);

        theirs.OwnerName.Should().Be("Otherly");
        room.Harness.State.RoomSnapshot.Should().BeSameAs(before);
        room.Harness.Fakes.SentToRoom<RoomInfoUpdatedMessageComposer>().Should().BeEmpty();
    }

    [Fact]
    public async Task The_inventory_names_its_pets_after_the_owner_again()
    {
        _world.AddPlayer(OWNER, "owner");
        _world.Db.Insert(
            new PetEntity
            {
                Id = PET,
                PlayerEntityId = OWNER,
                RoomEntityId = null,
                Name = "Rex",
                TypeId = 0,
                PaletteId = 1,
                BreedId = 1,
                Color = "FFFFFF",
                RarityLevel = 0,
            }
        );
        var inventory = await _world.NewInventoryAsync(OWNER, Ct);
        var state = GrainHarness.Get<InventoryLiveState>(inventory);

        GrainHarness.Replace(
            inventory,
            new InventoryPetModule(
                (InventoryGrain)inventory,
                state,
                _world.Db,
                _world.Fakes.Create<IPetBreedProvider>(),
                NullLogger.Instance
            )
        );
        GrainHarness.Replace(
            inventory,
            new InventoryBotModule((InventoryGrain)inventory, state, _world.Db, NullLogger.Instance)
        );

        (await inventory.GetPetSnapshotAsync(PET, Ct))!.OwnerName.Should().Be("owner");

        await inventory.OnOwnerRenamedAsync("Hutchy", Ct);

        (await inventory.GetPetSnapshotAsync(PET, Ct))!
            .OwnerName.Should()
            .Be("Hutchy", "a pet placed now names the owner as they are called");
    }

    private static RoomPetAvatar AddPet(WiredRoom room, int owner)
    {
        var pet = RoomPetAvatar.FromSnapshot(
            PET,
            new PetSnapshot
            {
                Id = PET,
                OwnerId = owner,
                OwnerName = "test",
                RoomId = null,
                Name = "Rex",
                Figure = new PetFigureSnapshot
                {
                    TypeId = 0,
                    PaletteId = 1,
                    Color = "FFFFFF",
                    BreedId = 0,
                    CustomParts = [],
                },
                Level = 1,
                Experience = 0,
                Energy = 100,
                Nutrition = 100,
                Respect = 0,
                RarityLevel = 0,
                HasSaddle = false,
                AnyoneCanRide = false,
                HasBreedingPermission = false,
                X = 4,
                Y = 4,
                Z = Altitude.Zero,
                Rotation = Rotation.South,
                CreatedAtUtc = new DateTime(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc),
                WateredAtUtc = new DateTime(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc),
                HarvestedAtUtc = null,
            }
        );

        pet.SetLogic(room.Harness.Fakes.Create<IRoomPetLogic>(PET));
        room.Harness.State.Pets.Add(pet);

        return pet;
    }

    private static RoomBotAvatar AddBot(WiredRoom room, int owner)
    {
        var bot = new RoomBotAvatar
        {
            ObjectId = BOT,
            BotId = BOT,
            OwnerId = owner,
            OwnerName = "test",
            RoomId = 1,
            Skills = [],
        };

        room.Harness.State.Bots.Add(bot);

        return bot;
    }
}
