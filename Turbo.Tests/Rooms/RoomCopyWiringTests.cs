using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Furniture.ExtraData;
using Turbo.Primitives.Rooms.Copies;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Snapshots.Wired;
using Turbo.Primitives.Rooms.Wired.Variable;
using Turbo.Rooms.Copies;
using Turbo.Rooms.Grains.Systems;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired;
using Turbo.Rooms.Wired;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// What names another furni in a copy names the one made for it here: a wired box's picks, the
/// furni a match box remembers, the variables a box uses and a teleporter's other half. Each is
/// read back from the loaded room, as its editor or the room itself would.
/// </summary>
public sealed class RoomCopyWiringTests : IDisposable
{
    private const long LAMP = 7001;
    private const long CHAIR = 7002;
    private const long MATCH = 7003;
    private const long CHANGE = 7004;
    private const long SCORE_BOX = 7005;
    private const long LEVEL_ADDON = 7006;

    private const string SCORE = "555000111";
    private const string SCORE_LEVEL = "555000222";

    private readonly RoomCopyWorld _copies = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _copies.Dispose();

    private static RoomCopy Copy(params RoomCopyFloorItem[] items) =>
        new()
        {
            Format = RoomCopy.FORMAT,
            Version = RoomCopy.VERSION,
            Complete = true,
            Room = new()
            {
                Name = "Lab",
                MaxUsers = 10,
                Settings = new(),
            },
            Model = new() { Map = ["00000", "00000", "00000", "00000"] },
            FloorItems = items,
        };

    private static RoomCopyFloorItem Item(
        long id,
        string name,
        int x,
        int y,
        RoomCopyWired? wired = null
    ) =>
        new()
        {
            Id = id,
            Name = name,
            X = x,
            Y = y,
            Wired = wired,
            Data = new() { Value = "1" },
        };

    private async Task<(WiredRoom Room, Func<long, int> IdOf, RoomCopyPlan Plan)> LoadAsync(
        RoomCopy copy
    )
    {
        _copies.DefineAll(copy);

        var built = await _copies.BuildAsync(copy, Ct);
        var rows = _copies.World.Rows();
        var copyIds = copy
            .FloorItems.Select(x => x.Id)
            .Concat(copy.WallItems.Select(x => -x.Id))
            .ToList();

        return (
            await _copies.LoadAsync(built.RoomId, Ct),
            id => rows[copyIds.IndexOf(id)].Id,
            built.Plan
        );
    }

    private static async Task<WiredDataSnapshot> OpenAsync(WiredRoom room, int boxId) =>
        (
            await room.Harness.Room.GetWiredDataSnapshotByFloorItemIdAsync(
                ActionContext.CreateForSystem(1),
                boxId,
                Ct
            )
        )!;

    [Fact]
    public async Task A_match_box_remembers_the_new_furni_as_the_old_ones_were_remembered()
    {
        var (room, idOf, plan) = await LoadAsync(
            Copy(
                Item(LAMP, "lamp", 1, 1),
                Item(CHAIR, "chair", 2, 1),
                Item(
                    MATCH,
                    "wf_act_match_to_sshot",
                    0,
                    3,
                    new()
                    {
                        Kind = WiredType.Action,
                        Ints = [1, 1, 1, 0, 0],
                        // The chair was never told: it is remembered as it stands.
                        Text = $"{LAMP},0,4,3,2,N",
                        Furni = [LAMP, CHAIR],
                        FurniSources = [100],
                        Delay = 6,
                    }
                )
            )
        );

        var box = await OpenAsync(room, idOf(MATCH));

        box.StuffIds.Should().Equal(idOf(LAMP), idOf(CHAIR));
        box.StringParam.Should().Be($"{idOf(LAMP)},0,4,3,2,N;{idOf(CHAIR)},1,0,2,1,N");
        box.DefinitionSpecifics.Should().Equal(6);
        plan.Notes.Should().ContainSingle(x => x.Text.StartsWith("Match boxes remember"));
    }

    [Fact]
    public async Task A_match_box_remembers_wall_furni_in_the_wall_scale_they_are_hung_in_here()
    {
        const long TOLD = 7101;
        const long STANDING = 7102;

        var copy = Copy(
            Item(
                MATCH,
                "wf_act_match_to_sshot",
                0,
                3,
                new()
                {
                    Kind = WiredType.Action,
                    Ints = [1, 1, 1, 0, 0],
                    // Told elsewhere than it hangs: state, rotation, x, y, height, offset.
                    Text = $"{-TOLD},0,4,1,0,31,13",
                    Furni = [-TOLD, -STANDING],
                    FurniSources = [100],
                    Delay = 0,
                }
            )
        ) with
        {
            WallItems =
            [
                new()
                {
                    Id = TOLD,
                    Name = "poster",
                    Position = ":w=0,1 l=4,20 l",
                },
                new()
                {
                    Id = STANDING,
                    Name = "poster",
                    Position = ":w=3,0 l=13,32 r",
                },
            ],
        };
        var small = copy with { Model = copy.Model! with { WallScale = RoomScaleType.Small } };

        var (_, idOf, _) = await LoadAsync(small);
        var box = _copies.World.Rows().Single(x => x.Id == idOf(MATCH));
        var snapshot = JsonNode
            .Parse(box.ExtraData!)![WiredWallSnapshotEntry.SECTION]
            .Deserialize<Dictionary<int, WiredWallSnapshotEntry>>(JsonSerializerOptions.Web)!;

        (snapshot[idOf(-TOLD)].WallOffset, snapshot[idOf(-TOLD)].Height).Should().Be((26, 62));
        (snapshot[idOf(-STANDING)].WallOffset, snapshot[idOf(-STANDING)].Height)
            .Should()
            .Be((26, 64));
    }

    [Fact]
    public async Task A_box_uses_the_variables_of_the_new_boxes_and_they_keep_what_the_room_held()
    {
        var copy = Copy(
            Item(
                SCORE_BOX,
                "wf_var_room",
                1,
                1,
                new()
                {
                    Kind = WiredType.Variable,
                    Ints = [(int)WiredAvailabilityType.Persistent],
                    Text = "score",
                }
            ),
            Item(
                LEVEL_ADDON,
                "wf_xtra_var_lvlup_system",
                1,
                1,
                new() { Kind = WiredType.Addon, Ints = [1, 1, 100, 50, 0] }
            ),
            Item(
                CHANGE,
                "wf_act_change_var_val",
                0,
                3,
                new()
                {
                    Kind = WiredType.Action,
                    Ints = [-10, 0, 1, 0, 0, -10, 0],
                    Variables = [SCORE, SCORE_LEVEL],
                    Delay = 0,
                }
            )
        ) with
        {
            Variables =
            [
                new()
                {
                    Id = SCORE,
                    Name = "score",
                    Availability = (int)WiredAvailabilityType.Persistent,
                    Values = [new() { Value = 42 }],
                },
                new() { Id = SCORE_LEVEL, Name = "score.current_level" },
            ],
        };

        var (room, idOf, _) = await LoadAsync(copy);
        var wired = FurnitureExtraDataSections.Read<WiredData>(
            room.FloorItem(idOf(CHANGE)).ExtraData,
            ExtraDataSectionType.WIRED,
            NullLogger.Instance
        );

        wired!
            .VariableIds.Should()
            .Equal(
                WiredVariableId.OfBox(idOf(SCORE_BOX)).ToString(),
                WiredVariableId.OfBox(idOf(LEVEL_ADDON), 0).ToString()
            );

        var system = room.Harness.Module<RoomWiredSystem>();
        await system.ProcessWiredAsync(room.Harness.NowMs(), dormant: false, Ct);
        var score = system.GetVariableById(WiredVariableId.OfBox(idOf(SCORE_BOX)));

        score.Should().NotBeNull();
        score!
            .TryGetValue(
                new(WiredVariableId.OfBox(idOf(SCORE_BOX)), WiredVariableTargetType.Global, 0),
                out var value
            )
            .Should()
            .BeTrue();
        value.Value.Should().Be(42);
    }

    [Fact]
    public async Task A_teleporter_leads_to_its_other_half_and_a_lone_one_nowhere()
    {
        _copies.Define("teleport_door", "teleport");

        var (room, idOf, plan) = await LoadAsync(
            Copy(
                Item(1, "teleport_door", 0, 0) with
                {
                    Extra = 2,
                },
                Item(2, "teleport_door", 3, 0) with
                {
                    Extra = 1,
                },
                Item(3, "teleport_door", 4, 0) with
                {
                    Extra = 999,
                }
            )
        );

        int? PartnerOf(long copyId) =>
            FurnitureExtraDataSections
                .Read<RoomLinkerData>(
                    room.FloorItem(idOf(copyId)).ExtraData,
                    RoomLinkerData.SECTION,
                    NullLogger.Instance
                )
                ?.ItemId;

        PartnerOf(1).Should().Be(idOf(2));
        PartnerOf(2).Should().Be(idOf(1));
        PartnerOf(3).Should().BeNull();
        plan.Notes.Should().ContainSingle(x => x.Text.Contains("lead nowhere") && x.Count == 1);
    }

    [Fact]
    public async Task What_names_a_furni_or_variable_that_did_not_come_is_dropped_and_said()
    {
        var copy = Copy(
            Item(LAMP, "lamp", 1, 1),
            Item(
                CHANGE,
                "wf_act_toggle_state",
                0,
                3,
                new()
                {
                    Kind = WiredType.Action,
                    Ints = [0],
                    Furni = [LAMP, 12345],
                    Variables = ["777"],
                    FurniSources = [100],
                }
            )
        );

        var (room, idOf, plan) = await LoadAsync(copy);

        (await OpenAsync(room, idOf(CHANGE))).StuffIds.Should().Equal(idOf(LAMP));
        plan.Notes.Select(x => x.Text)
            .Should()
            .Contain([
                "Wired boxes lose a picked furni that did not come along",
                "Wired boxes lose a variable whose box did not come along",
            ]);
    }

    [Fact]
    public async Task A_box_that_gives_rewards_comes_unset()
    {
        var (room, idOf, plan) = await LoadAsync(
            Copy(
                Item(
                    CHANGE,
                    "wf_act_give_reward",
                    0,
                    3,
                    new()
                    {
                        Kind = WiredType.Action,
                        Ints = [0, 0, 0, 0],
                        Text = "0,ADM,100",
                    }
                )
            )
        );

        room.FloorItem(idOf(CHANGE))
            .ExtraData.TryGetSection(ExtraDataSectionType.WIRED, out _)
            .Should()
            .BeFalse();
        plan.Notes.Should().ContainSingle(x => x.Text.Contains("only staff may set them"));
    }

    /// <summary>
    /// The lists the copy goes by, held to the boxes' own classes: a new box that remembers furni,
    /// or that only staff may save, has to be in them.
    /// </summary>
    [Fact]
    public void The_boxes_the_copy_treats_apart_are_those_the_classes_say()
    {
        var room = new WiredRoom(4, 4);
        var harness = room.Harness;
        var keeps = Property("KeepsFurniSnapshot");
        var keepsWall = Property("KeepsWallSnapshot");
        List<string> snapshot = [];
        List<string> floorOnly = [];
        List<string> staff = [];

        foreach (var logic in harness.LogicProvider.LogicTypes.Where(RoomCopyFurniState.IsWiredBox))
        {
            FurnitureWiredLogic? box = null;

            var item = room.AddFloorItem(100 + snapshot.Count, 0, 0, logic, createLogic: (_, ctx) =>
            {
                var made = harness.LogicProvider.CreateLogicInstance(logic, ctx);
                box = made as FurnitureWiredLogic;

                return made;
            });
            room.Harness.State.ItemsById.Remove(item.ObjectId);

            if (box is null)
                continue;

            RoomCopyWiredExport.KindOf(logic).Should().Be(box.WiredType, logic);

            if ((bool)keeps.GetValue(box)!)
            {
                snapshot.Add(logic);

                if (!(bool)keepsWall.GetValue(box)!)
                    floorOnly.Add(logic);
            }

            if (box.MinimumControllerLevelToSave >= RoomControllerType.Moderator)
                staff.Add(logic);
        }

        RoomCopyWiring.SNAPSHOT_BOXES.Should().BeEquivalentTo(snapshot);
        RoomCopyWiring.FLOOR_SNAPSHOT_BOXES.Should().BeEquivalentTo(floorOnly);
        RoomCopyWiring.STAFF_BOXES.Should().BeEquivalentTo(staff);

        static PropertyInfo Property(string name) =>
            typeof(FurnitureWiredLogic).GetProperty(
                name,
                BindingFlags.Instance | BindingFlags.NonPublic
            )!;
    }
}
