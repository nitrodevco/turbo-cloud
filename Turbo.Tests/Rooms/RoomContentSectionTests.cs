using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Orleans;
using Turbo.Database.Entities.Permissions;
using Turbo.Database.Entities.Room;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Packs;
using Turbo.Primitives.Packs.Enums;
using Turbo.Primitives.Players;
using Turbo.Primitives.Players.Permissions;
using Turbo.Primitives.Rooms.Copies;
using Turbo.Rooms.Copies;
using Turbo.Tests.Support;
using Xunit;
using static Turbo.Primitives.Packs.Enums.PackOutcome;

namespace Turbo.Tests.Rooms;

/// <summary>
/// Whole rooms in a pack (<c>docs/packs.md</c>), over the real installer, ledger and room copy
/// service: a room is built once for the hotel's owner or the player staff name, waits for the
/// furni the hotel lacks unless staff say otherwise, is never changed by a later version, and a
/// new pack takes the hotel's rooms by their id.
/// </summary>
public sealed class RoomContentSectionTests : IAsyncLifetime
{
    private const string KEY = "roompack";
    private const string LAMP = "lamp";
    private const string CHAIR = "pack_chair";

    /// <summary>The room the tests make copies of.</summary>
    private const int SOURCE = 1;

    private static readonly PlayerId STAFF = new(RoomCopyWorld.BUILDER);

    private static readonly JsonSerializerOptions WRITE = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private readonly RoomCopyWorld _copies = new();
    private IRoomCopyService _service = null!;
    private PackHarness _packs = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        var world = _copies.World;

        _service = await _copies.ServiceAsync(Ct);
        world.Fakes.Handlers["GetPlayerIdAsync"] = call =>
            Task.FromResult<PlayerId?>(
                ((string)call.Args[0]!).ToLowerInvariant() switch
                {
                    "owner" => RoomCopyWorld.OWNER,
                    "builder" => RoomCopyWorld.BUILDER,
                    _ => null,
                }
            );

        world.Db.Insert(
            new PlayerPermissionNodeEntity
            {
                PlayerEntityId = RoomCopyWorld.OWNER,
                Node = PermissionNodes.Permissions.SUPERUSER,
                Value = true,
            }
        );

        _packs = new PackHarness(world.Db, Section());
    }

    private RoomContentSection Section()
    {
        var world = _copies.World;

        return new RoomContentSection(
            _service,
            world.Fakes.Create<IFurnitureDefinitionProvider>(),
            world.Db,
            world.Fakes.Create<IGrainFactory>(),
            TimeProvider.System,
            NullLogger<RoomContentSection>.Instance
        );
    }

    public ValueTask DisposeAsync()
    {
        _packs.Dispose();
        _copies.Dispose();

        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task A_room_is_built_once_for_the_hotels_owner_and_never_again()
    {
        var file = await FileAsync(LAMP);

        var first = await InstallAsync("1.0.0", ("lobby", file));

        PackHarness.Outcomes(first).Should().Equal(("lobby", Given));

        var room = Rooms().Should().ContainSingle(x => x.Id != SOURCE).Subject;

        room.PlayerEntityId.Should().Be(RoomCopyWorld.OWNER);
        room.Name.Should().Be("room1", "a room in a pack keeps the name its file gives it");
        FurniOf(room.Id).Should().ContainSingle();

        // A later version says something else of the room: the room is its owner's by now.
        var changed = file.Replace("\"room1\"", "\"Renamed\"", StringComparison.Ordinal);

        PackHarness
            .Outcomes(await InstallAsync("1.1.0", ("lobby", changed)))
            .Should()
            .Equal(("lobby", Unchanged));
        PackHarness
            .Outcomes(
                await InstallAsync(
                    "1.2.0",
                    PackHarness.Choose(RoomContentSection.NAME, ("lobby", true)),
                    ("lobby", changed)
                )
            )
            .Should()
            .Equal(("lobby", Unchanged));
        PackHarness.Outcomes(await RetryAsync()).Should().Equal(("lobby", Unchanged));

        Rooms().Should().HaveCount(2);
        Room(room.Id).Name.Should().Be("room1");
    }

    [Fact]
    public async Task A_room_its_owner_deleted_is_built_a_second_time_only_when_staff_ask()
    {
        var file = await FileAsync(LAMP);

        await InstallAsync("1.0.0", ("lobby", file));

        var built = Rooms().Single(x => x.Id != SOURCE).Id;

        await using (var db = await _copies.World.Db.CreateDbContextAsync(Ct))
        {
            await db.Furnitures.Where(x => x.RoomEntityId == built).ExecuteDeleteAsync(Ct);
            await db.Rooms.Where(x => x.Id == built).ExecuteDeleteAsync(Ct);
        }

        PackHarness
            .Outcomes(await InstallAsync("1.1.0", ("lobby", file)))
            .Should()
            .Equal(("lobby", Removed));
        Rooms().Select(x => x.Id).Should().Equal(SOURCE);

        // Unless staff ask for it back.
        PackHarness
            .Outcomes(
                await RetryAsync(PackHarness.Choose(RoomContentSection.NAME, ("lobby", true)))
            )
            .Should()
            .Equal(("lobby", Given));
        Rooms().Should().HaveCount(2);
    }

    [Fact]
    public async Task A_room_waits_for_the_furni_the_hotel_lacks_and_is_built_as_they_arrive()
    {
        var file = await FileAsync(CHAIR);

        var install = await InstallAsync("1.0.0", ("lobby", file));
        var waiting = install.Report!.Sections.Single().Items.Single();

        waiting.Outcome.Should().Be(Waiting);
        waiting.Missing.Should().Equal(ContentNames.Furni(CHAIR));
        Rooms().Select(x => x.Id).Should().Equal(SOURCE);

        // Another furni arrives: not what the room waits for.
        _copies.Define("pack_table");
        await _packs.Installer.ArrivedAsync([ContentNames.Furni("pack_table")], Ct);

        Rooms().Select(x => x.Id).Should().Equal(SOURCE);

        _copies.Define(CHAIR);
        await _packs.Installer.ArrivedAsync([ContentNames.Furni(CHAIR)], Ct);

        var room = Rooms().Should().ContainSingle(x => x.Id != SOURCE).Subject;

        room.PlayerEntityId.Should().Be(RoomCopyWorld.OWNER);
        FurniOf(room.Id).Should().ContainSingle();
        (await LedgerAsync()).Should().Equal(("lobby", Given));

        // What arrives after it is built builds no second room.
        await _packs.Installer.ArrivedAsync([ContentNames.Furni(CHAIR)], Ct);

        Rooms().Should().HaveCount(2);
    }

    [Fact]
    public async Task Staff_may_have_a_room_built_without_the_furni_the_hotel_lacks()
    {
        var file = await FileAsync(CHAIR);

        var install = await InstallAsync(
            "1.0.0",
            new PackInstallOptions(STAFF) { RoomsWithoutMissingFurni = true },
            ("lobby", file)
        );

        PackHarness.Outcomes(install).Should().Equal(("lobby", Given));

        var room = Rooms().Should().ContainSingle(x => x.Id != SOURCE).Subject;

        FurniOf(room.Id).Should().BeEmpty("the hotel has no such furni to put in it");
    }

    [Fact]
    public async Task The_rooms_go_to_the_player_staff_name_and_a_room_that_waited_goes_to_them_too()
    {
        var install = await InstallAsync(
            "1.0.0",
            new PackInstallOptions(STAFF) { RoomOwner = " Builder " },
            ("now", await FileAsync(LAMP)),
            ("later", await FileAsync(CHAIR))
        );

        PackHarness.Outcomes(install).Should().Equal(("later", Waiting), ("now", Given));
        install.Report!.RoomOwner.Should().Be("Builder");
        (await _packs.Packs.FindAsync(KEY, Ct))!.Value.Ledger.RoomOwner.Should().Be("Builder");

        // Nobody names an owner as the furni arrives: the room goes where the others went.
        _copies.Define(CHAIR);
        await _packs.Installer.ArrivedAsync([ContentNames.Furni(CHAIR)], Ct);

        Rooms()
            .Where(x => x.Id != SOURCE)
            .Select(x => x.PlayerEntityId)
            .Should()
            .Equal(RoomCopyWorld.BUILDER, RoomCopyWorld.BUILDER);
    }

    [Fact]
    public async Task A_player_there_is_none_of_gets_no_rooms_and_an_empty_name_is_the_hotels_owner_again()
    {
        var file = await FileAsync(LAMP);

        var install = await InstallAsync(
            "1.0.0",
            new PackInstallOptions(STAFF) { RoomOwner = "nobody" },
            ("lobby", file)
        );
        var refused = install.Report!.Sections.Single().Items.Single();

        refused.Outcome.Should().Be(Refused);
        refused.Reason.Should().Be("There is no player called nobody.");
        Rooms().Select(x => x.Id).Should().Equal(SOURCE);

        var retry = await RetryAsync(new PackInstallOptions(STAFF) { RoomOwner = string.Empty });

        PackHarness.Outcomes(retry).Should().Equal(("lobby", Given));
        retry.Report!.RoomOwner.Should().BeNull();
        Rooms()
            .Single(x => x.Id != SOURCE)
            .PlayerEntityId.Should()
            .Be(RoomCopyWorld.OWNER, "nobody is named any more");
    }

    [Fact]
    public async Task A_hotel_with_no_owner_is_asked_whose_the_rooms_become()
    {
        await using (var db = await _copies.World.Db.CreateDbContextAsync(Ct))
            await db.PlayerPermissionNodes.ExecuteDeleteAsync(Ct);

        var install = await InstallAsync("1.0.0", ("lobby", await FileAsync(LAMP)));
        var refused = install.Report!.Sections.Single().Items.Single();

        refused.Outcome.Should().Be(Refused);
        refused.Reason.Should().Contain("say whose rooms these become");
        Rooms().Select(x => x.Id).Should().Equal(SOURCE);

        PackHarness
            .Outcomes(await RetryAsync(new PackInstallOptions(STAFF) { RoomOwner = "builder" }))
            .Should()
            .Equal(("lobby", Given));
        Rooms().Single(x => x.Id != SOURCE).PlayerEntityId.Should().Be(RoomCopyWorld.BUILDER);
    }

    [Fact]
    public async Task A_plan_builds_nothing_and_says_what_installing_would_do()
    {
        var file = await FileAsync(LAMP);

        PackHarness.Outcomes(await PlanAsync(("lobby", file))).Should().Equal(("lobby", Given));
        Rooms().Select(x => x.Id).Should().Equal(SOURCE);

        _copies.CanCreate = false;

        var full = (await PlanAsync(("lobby", file))).Report!.Sections.Single().Items.Single();

        full.Outcome.Should().Be(Refused);
        full.Reason.Should().Be("The owner already has as many rooms as they may (25).");
    }

    [Fact]
    public async Task A_file_that_is_no_room_copy_is_said_and_the_rooms_beside_it_are_built()
    {
        var install = await InstallAsync(
            "1.0.0",
            ("lobby", await FileAsync(LAMP)),
            ("broken", "{ \"format\": "),
            ("other", "{ \"format\": \"something-else\", \"version\": 1 }")
        );
        var section = install.Report!.Sections.Single();

        section.Faults.Should().ContainSingle().Which.Item.Should().Be("broken.json");
        section
            .Items.Select(x => (x.Key, x.Outcome))
            .Should()
            .Equal(("lobby", Given), ("other", Refused));
        section.Items.Single(x => x.Key == "other").Reason.Should().NotBeNullOrWhiteSpace();
        Rooms().Should().HaveCount(2);
    }

    [Fact]
    public async Task A_new_pack_takes_the_hotels_rooms_by_their_id_and_another_hotel_builds_them()
    {
        var world = _copies.World;

        await FileAsync(LAMP);

        await using (var db = await world.Db.CreateDbContextAsync(Ct))
            await db
                .Rooms.Where(x => x.Id == SOURCE)
                .ExecuteUpdateAsync(
                    x => x.SetProperty(r => r.NavigatorCategoryEntityId, RoomCopyWorld.CATEGORY),
                    Ct
                );

        var files = await _packs.ExportAsync(new ContentSelection(RoomContentSection.NAME, ["1"]));
        var (path, bytes) = files.Should().ContainSingle().Subject;

        path.Should().Be("content/rooms/1.json");

        var copy = JsonSerializer.Deserialize<RoomCopy>(bytes, JsonSerializerOptions.Web)!;

        copy.Format.Should().Be(RoomCopy.FORMAT);
        copy.Room!.CategoryName.Should().Be("Wired");

        // Rooms are never listed, so none can be taken whole; nor one the hotel has not.
        (
            await Awaiting(() =>
                _packs.ExportAsync(new ContentSelection(RoomContentSection.NAME, null))
            )
        )
            .Should()
            .Contain("one by one");
        (
            await Awaiting(() =>
                _packs.ExportAsync(new ContentSelection(RoomContentSection.NAME, ["999"]))
            )
        )
            .Should()
            .Contain("no 999");

        await InstallAsync("1.0.0", ("1", Encoding.UTF8.GetString(bytes)));

        var room = Rooms().Should().ContainSingle(x => x.Id != SOURCE).Subject;

        room.NavigatorCategoryEntityId.Should()
            .Be(RoomCopyWorld.CATEGORY, "the hotel has a category of that name");
        FurniOf(room.Id).Should().ContainSingle();
    }

    [Fact]
    public async Task A_room_brings_the_hotels_own_furni_in_it_to_a_new_pack()
    {
        // The hotel's furni, as far as the pack is told of it: the lamp is its own.
        var furni = new NotesContentSection(PackFurniture.SECTION, "Furniture", 15);
        using var packs = new PackHarness(_copies.World.Db, Section(), furni);

        await FileAsync(LAMP);
        furni.Put(PackFurniture.KeyOf(ProductType.Floor, LAMP), "Lamp");
        furni.Put(PackFurniture.KeyOf(ProductType.Floor, "other"), "Not in the room");

        var (rows, named) = await packs.DraftAsync(RoomContentSection.NAME, "1");

        rows.Should()
            .Equal($"{PackFurniture.SECTION} floor:{LAMP}", $"{RoomContentSection.NAME} 1");
        named.Should().BeEmpty();

        furni.Remove(PackFurniture.KeyOf(ProductType.Floor, LAMP));

        (await packs.DraftAsync(RoomContentSection.NAME, "1"))
            .Named.Should()
            .Equal(ContentNames.Furni(LAMP));
    }

    /// <summary>
    /// A room file as a pack made of the hotel holds it: the hotel's room <see cref="SOURCE"/> with one
    /// furni of that class in it, which the hotel has only when it is <see cref="LAMP"/>.
    /// </summary>
    private async Task<string> FileAsync(string className)
    {
        var world = _copies.World;

        if (FurniOf(SOURCE).Count == 0)
            world.AddFurni(101, RoomCopyWorld.BUILDER, _copies.Define(LAMP), SOURCE);

        var copy = (await _service.ExportAsync(SOURCE, Ct))!;

        return JsonSerializer
            .Serialize(copy, WRITE)
            .Replace($"\"{LAMP}\"", $"\"{className}\"", StringComparison.Ordinal);
    }

    private Task<PackResult> InstallAsync(
        string version,
        params (string Key, string File)[] rooms
    ) => InstallAsync(version, new PackInstallOptions(STAFF), rooms);

    private Task<PackResult> InstallAsync(
        string version,
        PackInstallOptions options,
        params (string Key, string File)[] rooms
    ) => _packs.InstallAsync(Package(version, rooms), options);

    private Task<PackResult> PlanAsync(params (string Key, string File)[] rooms) =>
        _packs.PlanAsync(Package("1.0.0", rooms));

    private Task<PackResult> RetryAsync(PackInstallOptions? options = null) =>
        _packs.InstallAgainAsync(options, KEY);

    private static byte[] Package(string version, (string Key, string File)[] rooms) =>
        PackHarness.Zip(
            KEY,
            version,
            [.. rooms.Select(x => ($"content/{RoomContentSection.NAME}/{x.Key}.json", x.File))]
        );

    private Task<(string Key, PackOutcome Outcome)[]> LedgerAsync() => _packs.LedgerAsync(KEY);

    private static async Task<string> Awaiting(Func<Task> export) =>
        (await export.Should().ThrowAsync<ArgumentException>()).Which.Message;

    private List<RoomEntity> Rooms()
    {
        using var db = _copies.World.Db.CreateDbContext();

        return [.. db.Rooms.AsNoTracking().OrderBy(x => x.Id)];
    }

    private RoomEntity Room(int id) => Rooms().Single(x => x.Id == id);

    private List<int> FurniOf(int room) =>
        [.. _copies.World.Rows().Where(x => x.RoomEntityId == room).Select(x => x.Id)];
}
