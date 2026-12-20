using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Turbo.Database.Entities.Movements;
using Turbo.Primitives.Furniture;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Movements;
using Turbo.Primitives.Movements.Enums;
using Turbo.Primitives.Rooms;
using Turbo.Primitives.Rooms.Copies;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// A room built from a copy of one on another hotel, as the panel asks for it: its plan, look and
/// settings, its furni, bots and pets with the movements that record them, and what staff are told
/// is left out. A room that cannot be furnished leaves nothing behind.
/// </summary>
public sealed class RoomCopyServiceTests : IDisposable
{
    private readonly RoomCopyWorld _copies = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _copies.Dispose();

    private static RoomCopy Copy() =>
        new()
        {
            Format = RoomCopy.FORMAT,
            Version = RoomCopy.VERSION,
            Complete = true,
            Room = new()
            {
                Name = "Wired lab",
                Description = "Copied",
                OwnerName = "Someone",
                DoorMode = (int)RoomDoorModeType.Locked,
                MaxUsers = 30,
                TradeMode = (int)RoomTradeModeType.Everyone,
                Tags = ["Wired"],
                AllowPets = true,
                Settings = new()
                {
                    AllowWalkThrough = true,
                    LeaveOnDoorTile = true,
                    IdleSleep = true,
                    IdleSleepSeconds = 300,
                    IdleKick = false,
                    IdleKickSeconds = 900,
                },
                Wired = new()
                {
                    ModifyMask = 8,
                    ReadMask = 9,
                    Timezone = "",
                },
            },
            Model = new()
            {
                Name = "model",
                Map = ["xxxxx", "x0000", "00000", "x0011"],
                DoorX = 0,
                DoorY = 2,
                DoorDirection = 2,
                WallHeight = 4,
                WallThickness = -2,
                FloorThickness = 1,
            },
            Paint = new() { Floor = "101", Landscape = "1.1" },
            FloorItems = [Item(11, "chair", 1, 1), Item(12, "lamp", 3, 3, z: 1.5, state: "2")],
        };

    private static RoomCopyFloorItem Item(
        long id,
        string name,
        int x,
        int y,
        double z = 0,
        string state = "0"
    ) =>
        new()
        {
            Id = id,
            Name = name,
            X = x,
            Y = y,
            Z = z,
            Rotation = 2,
            Data = new() { Value = state },
        };

    /// <summary>What the builds recorded, in order; the recorder's own mark of when it started left out.</summary>
    private async Task<List<AssetMovementOutboxEntity>> MovementsAsync()
    {
        await using var db = await _copies.World.Db.CreateDbContextAsync(Ct);

        return await db
            .AssetMovementOutbox.AsNoTracking()
            .Where(x => x.Cause == MovementCauses.ROOM_COPY)
            .OrderBy(x => x.Seq)
            .ToListAsync(Ct);
    }

    [Fact]
    public async Task The_room_has_the_plan_look_settings_and_furni_of_the_copy()
    {
        var chair = _copies.Define("chair");
        var lamp = _copies.Define("lamp");

        var built = await _copies.BuildAsync(Copy(), Ct);

        var room = _copies.Room(built.RoomId);
        room.PlayerEntityId.Should().Be(RoomCopyWorld.OWNER);
        room.Name.Should().Be("Copied");
        (room.DoorMode, room.PlayersMax, room.TradeType)
            .Should()
            .Be((RoomDoorModeType.Locked, 30, RoomTradeModeType.Everyone));
        (room.AllowPets, room.AllowBlocking, room.LeaveOnDoorTile).Should().Be((true, true, true));
        (room.IdleSleepEnabled, room.IdleSleepTimeoutSeconds, room.IdleAutokickEnabled)
            .Should()
            .Be((true, 300, false));
        (room.WallHeight, room.ThicknessWall, room.ThicknessFloor)
            .Should()
            .Be((4, RoomThicknessType.Thinnest, RoomThicknessType.Thick));
        (room.PaintFloor, room.PaintLandscape).Should().Be(("101", "1.1"));

        var model = room.RoomModelEntity;
        (model.Custom, model.DoorX, model.DoorY, model.DoorRotation)
            .Should()
            .Be((true, 0, 2, Rotation.East));
        _copies.Models.GetModelById(model.Id).Width.Should().Be(5, "the room can be entered now");

        _copies
            .World.Rows()
            .Select(x =>
                (
                    x.FurnitureDefinitionEntityId,
                    x.PlayerEntityId,
                    x.RoomEntityId,
                    x.X,
                    x.Y,
                    x.Z,
                    x.Rotation,
                    x.ExtraData
                )
            )
            .Should()
            .Equal(
                (chair, 1, room.Id, 1, 1, 0, Rotation.East, """{"stuff":{"Data":"0"}}"""),
                (lamp, 1, room.Id, 3, 3, 1.5, Rotation.East, """{"stuff":{"Data":"2"}}""")
            );
        _copies
            .World.Fakes.Log.Of("PublishListingChangesAsync")
            .Should()
            .ContainSingle("the navigator lists it with its tags and door");
    }

    [Fact]
    public async Task A_plan_the_hotel_has_is_used_and_not_copied()
    {
        _copies.Define("chair");
        _copies.Define("lamp");

        var copy = Copy() with
        {
            Model = new() { Name = "model", Map = ["00", "00"] },
            FloorItems = [],
        };
        var built = await _copies.BuildAsync(copy, Ct);

        built.Plan.Model.Should().Be("model");
        _copies.Room(built.RoomId).RoomModelEntityId.Should().Be(1);
    }

    [Fact]
    public async Task Bots_and_pets_come_as_they_were()
    {
        var copy = Copy() with
        {
            FloorItems = [],
            Bots =
            [
                new()
                {
                    Name = "Robbie",
                    Motto = "Hi",
                    Figure = "hd-180-1",
                    Gender = "F",
                    X = 2,
                    Y = 2,
                    Dance = 3,
                    Chat = "Hello\rWelcome;#;true;#;12;#;true",
                },
            ],
            Pets =
            [
                new()
                {
                    Name = "George",
                    Figure = "1 8 d4d4d4 1 2 -1 5",
                    Breed = 8,
                    X = 3,
                    Y = 1,
                    Rotation = 4,
                    Level = 3,
                    Experience = 210,
                    Energy = 90,
                    Happiness = 40,
                },
                new()
                {
                    Name = "Lost",
                    Figure = "1 8 D4D4D4",
                    X = 40,
                    Y = 1,
                },
            ],
        };

        var built = await _copies.BuildAsync(copy, Ct);

        await using var db = await _copies.World.Db.CreateDbContextAsync(Ct);
        var bot = await db.Bots.AsNoTracking().SingleAsync(Ct);
        var pet = await db.Pets.AsNoTracking().SingleAsync(Ct);

        (bot.RoomEntityId, bot.PlayerEntityId, bot.Name, bot.Gender, bot.DanceType)
            .Should()
            .Be((built.RoomId.Value, 1, "Robbie", AvatarGenderType.Female, (AvatarDanceType)3));
        (bot.ChatText, bot.AutoChat, bot.ChatDelaySeconds, bot.MixSentences)
            .Should()
            .Be(("Hello\nWelcome", true, 12, true));
        (pet.RoomEntityId, pet.Name, pet.TypeId, pet.PaletteId, pet.BreedId, pet.Color)
            .Should()
            .Be((built.RoomId.Value, "George", 1, 8, 8, "D4D4D4"));
        (pet.Level, pet.Experience, pet.Energy, pet.Nutrition, pet.Rotation)
            .Should()
            .Be((3, 210, 90, 40, Rotation.South));
        built.Plan.Notes.Should().ContainSingle(x => x.Text.StartsWith("Bots and pets outside"));

        (await MovementsAsync())
            .Select(x => (x.AssetKind, x.AssetId))
            .Should()
            .Equal((AssetKind.Bot, bot.Id), (AssetKind.Pet, pet.Id));
    }

    [Fact]
    public async Task Everything_made_is_one_recorded_operation_of_who_built_it()
    {
        _copies.Define("chair");
        _copies.Define("lamp");

        var built = await _copies.BuildAsync(
            Copy() with
            {
                Bots =
                [
                    new()
                    {
                        Name = "Robbie",
                        Figure = "hd-180-1",
                        X = 2,
                        Y = 2,
                        Chat = "",
                    },
                ],
            },
            Ct
        );

        var moved = await MovementsAsync();

        moved.Select(x => (int)x.Seq).Should().Equal(0, 1, 2);
        moved.Select(x => x.OperationId).Distinct().Should().ContainSingle();
        moved
            .Should()
            .OnlyContain(x =>
                x.Actor == RoomCopyWorld.BUILDER
                && x.FromKind == PlaceKind.None
                && x.ToKind == PlaceKind.Room
                && x.ToPlace == built.RoomId.Value
                && x.ToOwner == RoomCopyWorld.OWNER
            );
    }

    [Fact]
    public async Task Wall_furni_keep_their_place_note_and_presets()
    {
        _copies.Define("post.it", "stickie", ProductType.Wall);
        _copies.Define("roomdimmer", "dimmer", ProductType.Wall);

        var built = await _copies.BuildAsync(
            Copy() with
            {
                FloorItems = [],
                WallItems =
                [
                    new()
                    {
                        Id = 5,
                        Name = "post.it",
                        Position = ":w=3,2 l=9,63 l",
                        State = "FFFF33",
                        Sticky = new() { Color = "9CCEFF", Text = "Read me" },
                    },
                    new()
                    {
                        Id = 5,
                        Name = "roomdimmer",
                        Position = ":w=1,1 l=4,20 r",
                        State = "2,1,1,#74F5F5,200",
                        Presets =
                        [
                            new()
                            {
                                Id = 1,
                                Type = 1,
                                Color = "#74F5F5",
                                Brightness = 200,
                            },
                        ],
                    },
                    new()
                    {
                        Id = 6,
                        Name = "post.it",
                        Position = "nowhere",
                    },
                ],
            },
            Ct
        );

        var rows = _copies.World.Rows();

        rows.Should().HaveCount(2);
        WallPosition.TryParse(":w=3,2 l=9,63 l", out var at).Should().BeTrue();
        (rows[0].X, rows[0].Y, rows[0].WallOffset, rows[0].Rotation)
            .Should()
            .Be((at.X, at.Y, at.WallOffset, at.Rotation));
        rows[0].ExtraData.Should().Contain("9CCEFF Read me");
        rows[1].ExtraData.Should().Contain("#74F5F5").And.Contain("200");
        built.Plan.WallItems.Should().Be(2);
        built.Plan.Notes.Should().ContainSingle(x => x.Text.StartsWith("Wall furni whose place"));
    }

    [Fact]
    public async Task Wall_furni_counted_at_the_small_wall_scale_hang_where_they_did()
    {
        // Two of the backdrop pieces of Habbo's "Mr. B's Farm" (room 80318596), whose floor plan
        // comes with the scale flag set: the client reads their offsets at 32, and the hotel
        // sends its rooms at 64, where twice each offset is the same place.
        _copies.Define("easter_c17_countrybg", "default_wall", ProductType.Wall);
        _copies.Define("easter_c19_forrestbg", "default_wall", ProductType.Wall);

        var built = await _copies.BuildAsync(
            Copy() with
            {
                Model = Copy().Model! with { WallScale = RoomScaleType.Small },
                FloorItems = [],
                WallItems =
                [
                    new()
                    {
                        Id = 1,
                        Name = "easter_c17_countrybg",
                        Position = ":w=0,1 l=0,31 l",
                        State = "3",
                    },
                    new()
                    {
                        Id = 2,
                        Name = "easter_c19_forrestbg",
                        Position = ":w=3,0 l=13,32 r",
                        State = "0",
                    },
                ],
            },
            Ct
        );

        _copies
            .World.Rows()
            .Select(x => (x.X, x.Y, x.WallOffset, x.Z, x.Rotation))
            .Should()
            .Equal((0, 1, 0, 62.0, Rotation.South), (3, 0, 26, 64.0, Rotation.West));
        built
            .Plan.Notes.Should()
            .ContainSingle(x => x.Text.StartsWith("Wall furni counted at a wall scale of 32"))
            .Which.Count.Should()
            .Be(2);
    }

    [Fact]
    public async Task A_copy_whose_wall_scale_the_client_does_not_have_is_refused()
    {
        var outcome = await _copies.TryBuildAsync(
            Copy() with
            {
                Model = Copy().Model! with { WallScale = (RoomScaleType)48 },
            },
            Ct
        );

        outcome.Succeeded.Should().BeFalse();
        outcome.Problem.Should().Contain("scale of 48");
        _copies.World.Fakes.Log.Of("CreateRoomAsync").Should().BeEmpty();
    }

    [Fact]
    public async Task The_preview_says_what_is_left_out_and_makes_nothing()
    {
        _copies.Define("chair");
        _copies.Define("CF_50_goldbar");
        _copies.Define("present_gen", PresentData.LOGIC_NAME);

        var copy = Copy() with
        {
            Complete = false,
            Room = Copy().Room! with { DoorMode = (int)RoomDoorModeType.Password },
            FloorItems =
            [
                Item(1, "chair", 1, 1),
                Item(2, "chair", 30, 1),
                Item(3, "chair", 2, 1) with
                {
                    Temporary = true,
                },
                Item(4, "CF_50_goldbar", 2, 2),
                Item(5, "present_gen", 2, 2),
                Item(6, "only_there", 2, 2),
                Item(7, "only_there", 2, 2),
                new()
                {
                    Id = 8,
                    Sprite = 4711,
                    X = 1,
                    Y = 1,
                },
            ],
        };

        var plan = (await (await _copies.ServiceAsync(Ct)).PlanAsync(copy, Ct)).Value!;

        plan.FloorItems.Should().Be(1);
        (plan.Name, plan.CopiedFrom, plan.Width, plan.Length, plan.Model)
            .Should()
            .Be(("Wired lab", "Someone", 5, 4, null));
        plan.Missing.Should()
            .Equal(
                new RoomCopyMissingFurni("only_there", 2),
                new RoomCopyMissingFurni("floor sprite 4711", 1)
            );
        plan.Notes.Select(x => x.Text.Split(' ')[0] + " " + x.Text.Split(' ')[1])
            .Should()
            .BeEquivalentTo(
                "The script",
                "The room",
                "Furni outside",
                "Furni wired",
                "Credit furni",
                "Presents are"
            );
        _copies.World.Rows().Should().BeEmpty();
        _copies.World.Fakes.Log.Of("CreateRoomAsync").Should().BeEmpty();
    }

    [Fact]
    public async Task A_file_that_is_no_whole_copy_is_refused_with_why()
    {
        async Task<string> RefusalAsync(RoomCopy copy)
        {
            var outcome = await _copies.TryBuildAsync(copy, Ct);

            outcome.Succeeded.Should().BeFalse();

            return outcome.Problem!;
        }

        (await RefusalAsync(Copy() with { Format = "catalog" }))
            .Should()
            .Contain("not a room file");
        (await RefusalAsync(Copy() with { Version = 2 })).Should().Contain("layout 2");
        (await RefusalAsync(Copy() with { Room = null })).Should().Contain("no room in it");
        (await RefusalAsync(Copy() with { Model = new() { Map = ["xx", "xx"] } }))
            .Should()
            .Contain("no open tile");
        (await RefusalAsync(Copy() with { Model = new() { Map = [new string('0', 500)] } }))
            .Should()
            .Contain("at most");

        _copies.CanCreate = false;
        (await RefusalAsync(Copy())).Should().Contain("as many rooms as they may");
        _copies.World.Fakes.Log.Of("CreateRoomAsync").Should().BeEmpty();
    }

    [Fact]
    public async Task A_room_that_cannot_be_furnished_is_taken_away_again()
    {
        _copies.Define("chair");
        _copies.Define("lamp");
        _copies.World.Fakes.Handlers["TryGetPalette"] = _ =>
            throw new InvalidOperationException("The breeds did not load.");

        var build = () =>
            _copies.TryBuildAsync(
                Copy() with
                {
                    Pets =
                    [
                        new()
                        {
                            Name = "George",
                            Figure = "1 8 D4D4D4",
                            X = 1,
                            Y = 1,
                        },
                    ],
                },
                Ct
            );

        await build.Should().ThrowAsync<InvalidOperationException>();

        _copies.World.Rows().Should().BeEmpty("its furni were rolled back with the rest");
        _copies
            .World.Fakes.Log.Of(nameof(IRoomService.DeleteRoomAsync))
            .Should()
            .ContainSingle()
            .Which.Args[0]
            .Should()
            .BeOfType<Turbo.Primitives.Action.ActionContext>()
            .Which.RoomId.Value.Should()
            .Be(2, "the bare room the navigator made is undone");
    }
}
