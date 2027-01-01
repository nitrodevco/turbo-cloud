using System.Text.Json;
using System.Text.Json.Serialization;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Turbo.Database.Entities.Furniture;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Furniture.ExtraData;
using Turbo.Primitives.Rooms;
using Turbo.Primitives.Rooms.Copies;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Grains;
using Turbo.Primitives.Rooms.Snapshots.Wired;
using Turbo.Primitives.Rooms.Wired.Variable;
using Turbo.Primitives.WiredTrading.Enums;
using Turbo.Rooms.Wired;
using Turbo.Rooms.Wired.Storage;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// A room of the hotel saved as a file to share: built again from that file it is the same room, and
/// what is not the room's to share is nowhere in the file.
/// </summary>
public sealed class RoomCopyExportTests : IDisposable
{
    private const string LAMP = "lamp";
    private const string POSTER = "poster";
    private const string NOTE = "post.it";
    private const string MOODLIGHT = "roomdimmer";

    private const string SCORE = "555000111";
    private const string SCORE_LEVEL = "555000222";

    private static readonly JsonSerializerOptions WRITE = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private readonly RoomCopyWorld _copies = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _copies.Dispose();

    private async Task<RoomCopy?> ExportAsync(RoomId room) =>
        await (await _copies.ServiceAsync(Ct)).ExportAsync(room, Ct);

    /// <summary>The room as another hotel gets it: written to JSON and read back.</summary>
    private async Task<RoomCopy> ShareAsync(RoomId room) =>
        JsonSerializer.Deserialize<RoomCopy>(
            JsonSerializer.Serialize(await ExportAsync(room), WRITE),
            JsonSerializerOptions.Web
        )!;

    private List<FurnitureEntity> RowsOf(RoomId room) =>
        [.. _copies.World.Rows().Where(x => x.RoomEntityId == room.Value)];

    /// <summary>
    /// Every wired box of a room as its editor opens, with each furni it names said by its place among
    /// the room's furni, so that two rooms built alike read alike.
    /// </summary>
    private async Task<List<string>> BoxesAsync(RoomId id)
    {
        var rows = RowsOf(id);
        var places = rows.Select((x, i) => (x.Id, Place: i)).ToDictionary(x => x.Id, x => x.Place);
        var room = await _copies.LoadAsync(id, Ct);
        List<string> boxes = [];

        foreach (var row in rows)
        {
            if (
                await room.Harness.Room.GetWiredDataSnapshotByFloorItemIdAsync(
                    ActionContext.CreateForSystem(1),
                    row.Id,
                    Ct
                ) is
                { } box
            )
                boxes.Add(Describe(box, places[row.Id]));
        }

        return boxes;

        string Describe(WiredDataSnapshot box, int place) =>
            string.Join(
                " | ",
                $"{place} {box.WiredType} {box.Code}",
                string.Join(',', box.IntParams),
                string.Join(';', box.StringParam.Split(';').Select(Remembered)),
                string.Join(',', box.StuffIds.Select(x => places[x])),
                string.Join(',', box.StuffIds2.Select(x => places[x])),
                string.Join(',', box.VariableIds),
                string.Join(',', box.FurniSourceTypes.Select(x => x[0])),
                string.Join(',', box.PlayerSourceTypes.Select(x => x[0])),
                string.Join(',', box.DefinitionSpecifics)
            );

        string Remembered(string entry) =>
            entry.Split(',') is [var id, _, _, _, _, _] fields && int.TryParse(id, out var furni)
                ? string.Join(',', [$"#{places[furni]}", .. fields[1..]])
                : entry;
    }

    [Fact]
    public async Task Every_wired_box_of_a_room_built_from_the_export_opens_as_it_does_in_the_room()
    {
        using var stream = typeof(RoomCopyExportTests).Assembly.GetManifestResourceStream(
            "Rooms.Fixtures.room-copy-wired-test.json"
        )!;
        var capture = (
            await JsonSerializer.DeserializeAsync<RoomCopy>(stream, JsonSerializerOptions.Web, Ct)
        )!;
        _copies.DefineAll(capture);

        var room = (await _copies.BuildAsync(capture, Ct)).RoomId;
        var file = await ShareAsync(room);
        var again = await _copies.BuildAsync(file, Ct);

        file.Complete.Should().BeTrue();
        again.Plan.Missing.Should().BeEmpty();
        again.Plan.FloorItems.Should().Be(capture.FloorItems.Count);
        again.Plan.WiredBoxes.Should().Be(capture.FloorItems.Count(x => x.Wired is not null));
        RowsOf(again.RoomId)
            .Select(x => (x.FurnitureDefinitionEntityId, x.X, x.Y, x.Z, x.Rotation))
            .Should()
            .Equal(
                RowsOf(room).Select(x => (x.FurnitureDefinitionEntityId, x.X, x.Y, x.Z, x.Rotation))
            );

        var boxes = await BoxesAsync(room);

        boxes.Should().HaveCount(195);
        (await BoxesAsync(again.RoomId)).Should().Equal(boxes);
    }

    private static RoomCopyFloorItem Item(long id, string name, int x, int y) =>
        new()
        {
            Id = id,
            Name = name,
            X = x,
            Y = y,
            Z = 0.5,
            Rotation = 2,
        };

    /// <summary>A room with one of everything a copy brings whole.</summary>
    private RoomCopy Whole()
    {
        var lamp = _copies.Define(LAMP);
        _copies.Define("mannequin");
        _copies.Define("area");
        _copies.Define("badge_display");
        _copies.Define("vote_counter");
        _copies.Define("egg");
        _copies.Define("board");
        _copies.Define("teleport_door", "teleport");
        _copies.Define(POSTER, type: ProductType.Wall);
        _copies.Define(NOTE, "stickie", ProductType.Wall);
        _copies.Define(MOODLIGHT, "dimmer", ProductType.Wall);

        foreach (
            var wired in new[]
            {
                "wf_label",
                "wf_contract_trade",
                "wf_var_furni",
                "wf_xtra_var_lvlup_system",
                "wf_act_change_var_val",
                "wf_act_match_to_sshot",
                "wf_slc_furni_bytype",
                "wf_cnd_match_snapshot",
            }
        )
            _copies.Define(wired);

        return new()
        {
            Format = RoomCopy.FORMAT,
            Version = RoomCopy.VERSION,
            Complete = true,
            Summary = new(),
            Room = new()
            {
                Name = "Copied",
                Description = "One of everything",
                OwnerName = "owner",
                CategoryName = "Wired",
                DoorMode = (int)RoomDoorModeType.Locked,
                MaxUsers = 30,
                TradeMode = (int)RoomTradeModeType.Everyone,
                Tags = ["wired", "lab"],
                AllowPets = true,
                WhoCanMute = 1,
                WhoCanKick = 2,
                WhoCanBan = 1,
                ChatFlood = 2,
                Settings = new()
                {
                    AllowPetsEat = true,
                    AllowWalkThrough = true,
                    LeaveOnDoorTile = true,
                    IdleSleep = true,
                    IdleSleepSeconds = 300,
                    IdleKick = true,
                    IdleKickSeconds = 900,
                    MuteAllPets = true,
                },
                Wired = new()
                {
                    ModifyMask = 8,
                    ReadMask = 9,
                    Timezone = "Europe/Amsterdam",
                },
            },
            Model = new()
            {
                Map = ["xxxxxx", "x00000", "000000", "x00011"],
                DoorX = 0,
                DoorY = 2,
                DoorDirection = 2,
                WallHeight = 4,
                HideWalls = true,
                WallThickness = -2,
                FloorThickness = 1,
                // The file says the scale its wall places count in: the one this hotel sends.
                WallScale = RoomScaleType.Normal,
            },
            Paint = new()
            {
                Floor = "101",
                Wallpaper = "201",
                Landscape = "1.1",
            },
            FloorItems =
            [
                Item(11, LAMP, 1, 1) with
                {
                    Data = new() { Value = "2" },
                },
                Item(12, "mannequin", 2, 1) with
                {
                    Data = new()
                    {
                        Kind = RoomCopyStuffKind.Map,
                        Map = new Dictionary<string, string?>
                        {
                            ["GENDER"] = "M",
                            ["FIGURE"] = "hd-1",
                        },
                    },
                },
                Item(13, "area", 3, 1) with
                {
                    Data = new() { Kind = RoomCopyStuffKind.Numbers, Numbers = [1, 2, 3, 4, 0] },
                },
                Item(14, "badge_display", 4, 1) with
                {
                    Data = new() { Kind = RoomCopyStuffKind.Strings, Strings = ["1", "ADM"] },
                },
                Item(15, "vote_counter", 5, 1) with
                {
                    Data = new()
                    {
                        Kind = RoomCopyStuffKind.Vote,
                        Value = "1",
                        Result = 7,
                    },
                },
                Item(16, "egg", 1, 2) with
                {
                    Data = new()
                    {
                        Kind = RoomCopyStuffKind.Crackable,
                        Value = "3",
                        Hits = 4,
                        Target = 10,
                    },
                },
                Item(17, "board", 2, 2) with
                {
                    Data = new()
                    {
                        Kind = RoomCopyStuffKind.Highscore,
                        Value = "1",
                        ScoreType = 2,
                        ClearType = 3,
                    },
                },
                Item(18, "teleport_door", 3, 2) with
                {
                    Extra = 19,
                    Data = new() { Value = "0" },
                },
                Item(19, "teleport_door", 4, 2) with
                {
                    Extra = 18,
                    Data = new() { Value = "0" },
                },
                Item(20, "wf_label", 5, 2) with
                {
                    Label = new()
                    {
                        Text = "Start here",
                        Color = 2651759,
                        Visibility = (int)FurnitureLabelVisibilityType.Everyone,
                        AlwaysOpen = true,
                    },
                },
                Item(21, "wf_contract_trade", 5, 3) with
                {
                    Contract = new()
                    {
                        Type = (int)WiredContractType.Trade,
                        Give =
                        [
                            [new() { Amount = 5, Coins = true }],
                            [
                                new()
                                {
                                    Amount = 2,
                                    Name = LAMP,
                                    Wall = false,
                                    Sprite = lamp,
                                    Poster = "",
                                },
                            ],
                        ],
                        Get = [new() { Amount = 9, Coins = true }],
                        ReceiveText = "",
                        LayoutType = "generic",
                        RewardCategory = (int)WiredEarningsCategory.Games,
                        RewardText = "",
                    },
                },
                Item(22, "wf_var_furni", 1, 3) with
                {
                    Wired = new()
                    {
                        Kind = WiredType.Variable,
                        Ints = [1, (int)WiredAvailabilityType.Persistent],
                        Text = "score",
                    },
                },
                Item(23, "wf_xtra_var_lvlup_system", 1, 3) with
                {
                    Wired = new()
                    {
                        Kind = WiredType.Addon,
                        Ints = [255, 1, 100, 50, 0],
                        Text = "",
                    },
                },
                Item(24, "wf_act_change_var_val", 2, 3) with
                {
                    Wired = new()
                    {
                        Kind = WiredType.Action,
                        Ints = [0, 0, 1, 0, 0, 0, 0],
                        Text = "",
                        // The room's own, an add-on's, one every room has, and none.
                        Variables = [SCORE, SCORE_LEVEL, "-120", "0"],
                        Furni = [11],
                        Furni2 = [-31],
                        FurniSources = [100, 101],
                        UserSources = [0],
                        Delay = 4,
                    },
                },
                Item(25, "wf_act_match_to_sshot", 2, 3) with
                {
                    Wired = new()
                    {
                        Kind = WiredType.Action,
                        Ints = [1, 1, 1, 1, 0],
                        // Both stood elsewhere when the box was set.
                        Text = "11,0,4,3,2,150;-31,1,4,5,1,20,9",
                        Furni = [11, -31],
                        FurniSources = [100],
                        Delay = 0,
                    },
                },
                Item(26, "wf_slc_furni_bytype", 3, 3) with
                {
                    Wired = new()
                    {
                        Kind = WiredType.Selector,
                        Ints = [1],
                        Text = "",
                        Furni = [11],
                        FurniSources = [100],
                        IsFilter = true,
                        IsInvert = false,
                    },
                },
                Item(27, "wf_cnd_match_snapshot", 3, 3) with
                {
                    Wired = new()
                    {
                        Kind = WiredType.Condition,
                        Ints = [1, 0, 0, 0],
                        Text = "11,2,2,1,1,50",
                        Furni = [11],
                        FurniSources = [100],
                        Quantifier = 1,
                    },
                },
                // A box nobody has set yet.
                Item(28, "wf_act_match_to_sshot", 4, 3),
            ],
            WallItems =
            [
                new()
                {
                    Id = 31,
                    Name = POSTER,
                    Position = ":w=2,1 l=9,63 l",
                    State = "24",
                },
                new()
                {
                    Id = 32,
                    Name = NOTE,
                    Position = ":w=3,1 l=4,20 r",
                    State = "9CCEFF",
                    Sticky = new() { Color = "9CCEFF", Text = "Read me, then go" },
                },
                new()
                {
                    Id = 33,
                    Name = MOODLIGHT,
                    Position = ":w=4,1 l=1,30 l",
                    State = "2,2,2,#74F5F5,200",
                    Presets =
                    [
                        Preset(1, "#000000", 255),
                        Preset(2, "#74F5F5", 200) with
                        {
                            Type = 2,
                        },
                        Preset(3, "#EA4532", 100),
                    ],
                },
            ],
            Variables =
            [
                new()
                {
                    Id = SCORE,
                    Name = "score",
                    Target = (int)WiredVariableTargetType.Furni,
                    Availability = (int)WiredAvailabilityType.Persistent,
                    Values =
                    [
                        new() { Furni = 11, Value = 42 },
                        new() { Furni = -31, Value = 7_000_000_000 },
                    ],
                },
                new()
                {
                    Id = SCORE_LEVEL,
                    Name = "score.current_level",
                    Target = (int)WiredVariableTargetType.Furni,
                    Availability = (int)WiredAvailabilityType.Persistent,
                },
            ],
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
                    Z = 1.5,
                    Rotation = 4,
                    Dance = 3,
                    Chat = "Hello\nWelcome;#;true;#;12;#;true",
                },
            ],
            Pets =
            [
                new()
                {
                    Name = "George",
                    Figure = "1 8 D4D4D4 1 2 -1 5",
                    Breed = 8,
                    X = 3,
                    Y = 1,
                    Rotation = 4,
                    Saddle = true,
                    Level = 3,
                    Experience = 210,
                    Energy = 90,
                    Happiness = 40,
                    Respect = 6,
                    Rarity = 2,
                },
            ],
        };

        static RoomCopyDimmerPreset Preset(int id, string color, int brightness) =>
            new()
            {
                Id = id,
                Type = 1,
                Color = color,
                Brightness = brightness,
            };
    }

    /// <summary>
    /// The export with the ids of the copy the room was built from, which had its furni in the same
    /// order; a variable is known by its name, and one the copy does not list keeps its id.
    /// </summary>
    private static RoomCopy WithIdsOf(RoomCopy copy, RoomCopy export)
    {
        var ids = export
            .FloorItems.Zip(copy.FloorItems, (now, was) => (Now: now.Id, Was: was.Id))
            .Concat(
                export.WallItems.Zip(copy.WallItems, (now, was) => (Now: -now.Id, Was: -was.Id))
            )
            .ToDictionary(x => x.Now, x => x.Was);
        var variables = export.Variables.ToDictionary(
            x => x.Id!,
            x => copy.Variables.FirstOrDefault(y => y.Name == x.Name)?.Id ?? x.Id!
        );

        string Remembered(string entry)
        {
            var fields = entry.Split(',');

            return fields.Length < 6
                ? entry
                : string.Join(',', [$"{ids[long.Parse(fields[0])]}", .. fields[1..]]);
        }

        return export with
        {
            FloorItems =
            [
                .. export.FloorItems.Select(x =>
                    x with
                    {
                        Id = ids[x.Id],
                        Sprite = 0,
                        Extra = x.Extra == 0 ? 0 : ids[x.Extra],
                        Wired = x.Wired is not { } wired
                            ? null
                            : wired with
                            {
                                Text = string.Join(
                                    ';',
                                    (wired.Text ?? "").Split(';').Select(Remembered)
                                ),
                                Furni = [.. wired.Furni.Select(f => ids[f])],
                                Furni2 = [.. wired.Furni2.Select(f => ids[f])],
                                Variables =
                                [
                                    .. wired.Variables.Select(v =>
                                        variables.GetValueOrDefault(v, v)
                                    ),
                                ],
                            },
                    }
                ),
            ],
            WallItems = [.. export.WallItems.Select(x => x with { Id = -ids[-x.Id], Sprite = 0 })],
            Variables =
            [
                .. export.Variables.Select(x =>
                    x with
                    {
                        Id = variables[x.Id!],
                        Values =
                        [
                            .. x.Values.Select(v =>
                                v with
                                {
                                    Furni = v.Furni is { } f ? ids[f] : null,
                                }
                            ),
                        ],
                    }
                ),
            ],
        };
    }

    [Fact]
    public async Task The_file_has_everything_the_room_was_built_from()
    {
        var copy = Whole();
        var built = await _copies.BuildAsync(copy, Ct);

        var file = WithIdsOf(copy, await ShareAsync(built.RoomId));

        file.Room.Should().BeEquivalentTo(copy.Room);
        file.Model.Should().BeEquivalentTo(copy.Model);
        file.Paint.Should().Be(copy.Paint);
        file.FloorItems.Should().BeEquivalentTo(copy.FloorItems, x => x.WithStrictOrdering());
        file.WallItems.Should().BeEquivalentTo(copy.WallItems, x => x.WithStrictOrdering());
        file.Bots.Should().BeEquivalentTo(copy.Bots);
        file.Pets.Should().BeEquivalentTo(copy.Pets);
        file.Variables.Where(x => copy.Variables.Any(y => y.Name == x.Name))
            .Should()
            .BeEquivalentTo(copy.Variables);
        file.Summary!.Notes.Should().BeEmpty();
    }

    [Fact]
    public async Task What_is_not_the_rooms_to_share_is_not_in_the_file()
    {
        const int VISITOR = 987654;
        var world = _copies.World;
        var room = new RoomId(1);

        await using (var db = await world.Db.CreateDbContextAsync(Ct))
            await db
                .Rooms.Where(x => x.Id == room.Value)
                .ExecuteUpdateAsync(
                    x =>
                        x.SetProperty(r => r.DoorMode, RoomDoorModeType.Password)
                            .SetProperty(r => r.Password, "secret-password")
                            .SetProperty(r => r.HideOwner, true),
                    Ct
                );

        Add(101, "wf_xtra_var_web_api", Wired("secret-read\tsecret-write"));
        Add(102, "wf_act_give_reward", Wired("secret-reward"));
        Add(
            103,
            "gift",
            Section(
                ExtraDataSectionType.STUFF,
                new { Data = new Dictionary<string, string> { ["MESSAGE"] = "secret-message" } }
            ),
            "present"
        );
        Add(
            104,
            "wf_highscore",
            Section(
                ExtraDataSectionType.STUFF,
                new
                {
                    Data = "1",
                    ScoreType = 2,
                    ClearType = 0,
                    Entries = new[] { new { Score = 5, Users = new[] { "secret-player" } } },
                }
            ),
            "default_floor"
        );

        var visitors = new KeyValueStore();
        visitors.Store[new(WiredVariableId.OfBox(105), WiredVariableTargetType.User, VISITOR)] =
            new(11);
        Add(
            105,
            "wf_var_user",
            $$"""
            {
              "wired": {{JsonSerializer.Serialize(
                new WiredData { IntParams = [10, 1], StringParam = "visits" }
            )}},
              "storage": {{JsonSerializer.Serialize(visitors)}}
            }
            """
        );
        // In a chest of the room, not in the room.
        world.AddFurni(106, RoomCopyWorld.BUILDER, _copies.Define("secret_in_a_chest"), null);

        var file = JsonSerializer.Serialize(await ExportAsync(room), WRITE);

        file.Should().Contain("wf_xtra_var_web_api").And.Contain("visits");
        file.Should().NotContainEquivalentOf("secret").And.NotContain($"{VISITOR}");
        file.Should().NotContain("\"builder\"", "the room hides whose it is");

        var plan = await (await _copies.ServiceAsync(Ct)).PlanAsync(
            JsonSerializer.Deserialize<RoomCopy>(file, JsonSerializerOptions.Web)!,
            Ct
        );

        plan.Value!.Notes.Select(x => x.Text)
            .Should()
            .Contain(x => x.StartsWith("The room had a password"))
            .And.Contain(x => x.StartsWith("Web API add-ons come unset"))
            .And.Contain(x => x.StartsWith("Boxes that give rewards come unset"))
            .And.Contain(x => x.StartsWith("Presents are left out"));

        void Add(int id, string name, string extraData, string? logic = null) =>
            world.AddFurni(
                id,
                RoomCopyWorld.BUILDER,
                _copies.Define(name, logic),
                room.Value,
                extraData: extraData
            );

        static string Section(string name, object section) =>
            JsonSerializer.Serialize(new Dictionary<string, object> { [name] = section });

        static string Wired(string text) =>
            Section(ExtraDataSectionType.WIRED, new WiredData { StringParam = text });
    }

    [Fact]
    public async Task What_the_room_waits_to_write_is_written_first()
    {
        var world = _copies.World;
        world.AddFurni(101, RoomCopyWorld.BUILDER, _copies.Define(LAMP), 1, x: 0);
        world.Fakes.Handlers[nameof(IRoomPersistenceGrain.FlushNowAsync)] = call =>
        {
            call.Key.Should().Be(1L);

            using var db = world.Db.CreateDbContext();
            db.Furnitures.ExecuteUpdate(x => x.SetProperty(f => f.X, 1));

            return Task.CompletedTask;
        };

        (await ExportAsync(1))!.FloorItems.Should().ContainSingle().Which.X.Should().Be(1);

        (await ExportAsync(999)).Should().BeNull("there is no such room");
        world
            .Fakes.Log.Of(nameof(IRoomPersistenceGrain.FlushNowAsync))
            .Should()
            .ContainSingle("a room there is none of has nothing to write");
    }

    [Fact]
    public async Task Lent_furni_come_along_and_what_does_not_is_said()
    {
        var world = _copies.World;
        var lamp = _copies.Define(LAMP);

        var gone = _copies.Define("gone");
        var known = world.Fakes.Handlers["TryGetDefinition"];

        world.Fakes.Handlers["TryGetDefinition"] = call =>
            (int)call.Args[0]! == gone ? null : known(call);
        world.AddFurni(101, RoomCopyWorld.BUILDER, gone, 1);
        world.AddFurni(
            102,
            RoomCopyWorld.BUILDER,
            _copies.Define("tv"),
            1,
            extraData: $$"""{ "{{YoutubeDisplayData.SECTION}}": { "playlistId": "abc" } }"""
        );
        world.Db.Insert(
            new BuildersClubFurnitureEntity
            {
                RoomEntityId = 1,
                RoomObjectId = 2_000_000_001,
                FurnitureDefinitionEntityId = lamp,
                PlacedByPlayerEntityId = RoomCopyWorld.BUILDER,
                X = 1,
            }
        );

        var file = (await ExportAsync(1))!;

        file.FloorItems.Select(x => (x.Id, x.Name))
            .Should()
            .Equal((102, "tv"), (2_000_000_001, LAMP));
        file.Summary!.Notes.Should()
            .Equal(
                "Furni the hotel it came from has no definition of are not in the file",
                "Video displays come without the playlist they were set to"
            );
    }
}
