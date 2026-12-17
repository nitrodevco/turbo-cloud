using System.Text.Json;
using FluentAssertions;
using Turbo.Primitives.Action;
using Turbo.Primitives.Rooms.Copies;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Rooms;

/// <summary>
/// A room the QX script "Room Copy" wrote from Habbo's client (hhus, 2026-12-17: one of nearly
/// every wired box, 195 with their editors read), built and loaded here: every box opens with what
/// Habbo's editor showed.
/// </summary>
public sealed class RoomCopyCaptureTests : IDisposable
{
    private readonly RoomCopyWorld _copies = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _copies.Dispose();

    private static RoomCopy Capture()
    {
        using var stream = typeof(RoomCopyCaptureTests).Assembly.GetManifestResourceStream(
            "Rooms.Fixtures.room-copy-wired-test.json"
        )!;

        return JsonSerializer.Deserialize<RoomCopy>(stream, JsonSerializerOptions.Web)!;
    }

    [Fact]
    public async Task Every_wired_box_opens_as_it_did_on_Habbo()
    {
        var copy = Capture();
        _copies.DefineAll(copy);

        var built = await _copies.BuildAsync(copy, Ct);
        var room = await _copies.LoadAsync(built.RoomId, Ct);
        var rows = _copies.World.Rows();

        rows.Should().HaveCount(copy.FloorItems.Count);

        // The rows were made in the copy's order.
        var ids = copy
            .FloorItems.Select((x, i) => (x.Id, rows[i].Id))
            .ToDictionary(x => x.Item1, x => x.Item2);
        List<string> wrong = [];

        for (var i = 0; i < rows.Count; i++)
        {
            if (copy.FloorItems[i] is not { Wired: { } wired } item)
                continue;

            var name = $"{item.Name} at {item.X},{item.Y}";

            if (
                await room.Harness.Room.GetWiredDataSnapshotByFloorItemIdAsync(
                    ActionContext.CreateForSystem(1),
                    rows[i].Id,
                    Ct
                )
                is not { } shown
            )
            {
                wrong.Add($"{name}: {room.FloorItem(rows[i].Id).Logic.GetType().Name}");

                continue;
            }

            void Check<T>(string what, IEnumerable<T> was, IEnumerable<T> now)
            {
                if (!was.SequenceEqual(now))
                    wrong.Add(
                        $"{name}: {what} [{string.Join(',', was)}] -> [{string.Join(',', now)}]"
                    );
            }

            Check("kind", [wired.Kind], [shown.WiredType]);
            Check("ints", wired.Ints, shown.IntParams);
            Check("text", [wired.Text ?? ""], [shown.StringParam]);
            Check("furni", wired.Furni.Select(x => ids[x]), shown.StuffIds);
            Check("furni2", wired.Furni2.Select(x => ids[x]), shown.StuffIds2);
            Check(
                "variables",
                wired.Variables.Select(x => x ?? "0"),
                shown.VariableIds.Select(x => x.ToString())
            );
            Check(
                "furni sources",
                wired.FurniSources,
                shown.FurniSourceTypes.Select(x =>
                    (int)WiredFurniSourceTypeExtensions.GetProtocolId(x[0])
                )
            );
            Check(
                "user sources",
                wired.UserSources,
                shown.PlayerSourceTypes.Select(x =>
                    (int)WiredPlayerSourceTypeExtensions.GetProtocolId(x[0])
                )
            );
        }

        // What a box's own rules make of a box never saved on Habbo: a fresh one opens there with an
        // int its editor neither reads nor sends, which a save (there too) drops or sets to 0.
        wrong
            .Should()
            .BeEquivalentTo(
                "wf_trg_walks_on_furni at 1,1: ints [0] -> []",
                "wf_act_match_to_sshot at 4,23: ints [0,0,0,0,1] -> [0,0,0,0,0]",
                "wf_xtra_var_lvlup_system at 23,18: ints [0,1,100,50,50] -> [0,1,100,50,0]",
                "wf_xtra_or_eval at 24,32: furni sources [] -> [100]"
            );
    }

    /// <summary>Who may not read wired on Habbo still gets its boxes, to set up in the new room.</summary>
    [Fact]
    public async Task Boxes_whose_settings_were_not_read_come_along_unset()
    {
        const string NOTE = "No right to read wired here";

        var read = Capture();
        var copy = read with
        {
            Summary = new() { Notes = [NOTE] },
            FloorItems = [.. read.FloorItems.Select(x => x with { Wired = null, Contract = null })],
        };
        _copies.DefineAll(copy);

        var built = await _copies.BuildAsync(copy, Ct);
        var room = await _copies.LoadAsync(built.RoomId, Ct);
        var rows = _copies.World.Rows();

        rows.Should().HaveCount(read.FloorItems.Count);
        built.Plan.WiredBoxes.Should().Be(0);
        built.Plan.Notes.Should().Contain(x => x.Text == NOTE);

        for (var i = 0; i < rows.Count; i++)
        {
            if (read.FloorItems[i] is not { Wired: { } wired } item)
                continue;

            var shown = await room.Harness.Room.GetWiredDataSnapshotByFloorItemIdAsync(
                ActionContext.CreateForSystem(1),
                rows[i].Id,
                Ct
            );

            shown.Should().NotBeNull($"{item.Name} opens to be set up");
            shown!.WiredType.Should().Be(wired.Kind, item.Name);
            shown.StuffIds.Should().BeEmpty(item.Name);
        }
    }
}
