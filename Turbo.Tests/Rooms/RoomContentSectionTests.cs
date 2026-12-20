using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Orleans;
using Turbo.Database.Entities.Room;
using Turbo.Plugins;
using Turbo.Plugins.Configuration;
using Turbo.Plugins.Content;
using Turbo.Plugins.Data;
using Turbo.Primitives.Players;
using Turbo.Primitives.Players.Accounts;
using Turbo.Primitives.Plugins;
using Turbo.Primitives.Plugins.Content;
using Turbo.Primitives.Plugins.Enums;
using Turbo.Primitives.Rooms.Copies;
using Turbo.Rooms.Copies;
using Turbo.Runtime.AssemblyProcessing;
using Turbo.Tests.Support;
using Xunit;
using static Turbo.Primitives.Plugins.Enums.PluginContentOutcome;

namespace Turbo.Tests.Rooms;

/// <summary>
/// Whole rooms in a plugin's content (<c>docs/packs.md</c>), over the real plugin manager, ledger
/// and room copy service: a room is built once for the hotel's owner or the player staff name,
/// waits for the furni the hotel lacks unless staff say otherwise, is never changed by a later
/// version, stays when the plugin goes, and a new plugin takes the hotel's rooms by their id.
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
    private readonly HotelOwner _owner = new() { Player = RoomCopyWorld.OWNER };
    private readonly string _folder = Path.Combine(
        Path.GetTempPath(),
        "turbo-room-content-" + Guid.NewGuid().ToString("N")
    );
    private IRoomCopyService _service = null!;
    private PluginAdministration _plugins = null!;
    private PluginContent _content = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        Directory.CreateDirectory(_folder);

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

        var ledger = new PluginContentLedger(world.Db);
        var host = new ServiceCollection()
            .AddSingleton<IContentSection>(
                new RoomContentSection(
                    _service,
                    _owner,
                    world.Db,
                    world.Fakes.Create<IGrainFactory>(),
                    NullLogger<RoomContentSection>.Instance
                )
            )
            .AddSingleton(sp => new PluginManager(
                sp,
                new AssemblyProcessor([]),
                Options.Create(
                    new PluginConfig { PluginFolderPath = _folder, UploadEnabled = true }
                ),
                NullLogger<PluginManager>.Instance
            ))
            .BuildServiceProvider();
        var tables = new PluginTables(
            world.Db,
            TestDatabaseDump.Create(),
            NullLogger<PluginTables>.Instance
        );

        _content = new PluginContent(host, ledger, NullLogger<PluginContent>.Instance);
        _plugins = new PluginAdministration(
            host.GetRequiredService<PluginManager>(),
            tables,
            [
                tables,
                new PluginContentData(_content, ledger, NullLogger<PluginContentData>.Instance),
            ],
            NullLogger<PluginAdministration>.Instance,
            _content
        );
    }

    public ValueTask DisposeAsync()
    {
        _copies.Dispose();

        if (Directory.Exists(_folder))
            Directory.Delete(_folder, recursive: true);

        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task A_room_is_built_once_for_the_hotels_owner_and_never_again()
    {
        var file = await FileAsync(LAMP);

        var first = await InstallAsync("1.0.0", ("lobby", file));

        Outcomes(first).Should().Equal(("lobby", Given));

        var room = Rooms().Should().ContainSingle(x => x.Id != SOURCE).Subject;

        room.PlayerEntityId.Should().Be(RoomCopyWorld.OWNER);
        room.Name.Should().Be("room1", "a room in a pack keeps the name its file gives it");
        FurniOf(room.Id).Should().ContainSingle();

        // A later version says something else of the room: the room is its owner's by now.
        var changed = file.Replace("\"room1\"", "\"Renamed\"", StringComparison.Ordinal);

        Outcomes(await InstallAsync("1.1.0", ("lobby", changed)))
            .Should()
            .Equal(("lobby", Unchanged));
        Outcomes(
                await InstallAsync(
                    "1.2.0",
                    new PluginContentOptions(STAFF, Overwrite: true),
                    ("lobby", changed)
                )
            )
            .Should()
            .Equal(("lobby", Unchanged));
        Outcomes(await RetryAsync()).Should().Equal(("lobby", Unchanged));

        Rooms().Should().HaveCount(2);
        Room(room.Id).Name.Should().Be("room1");
    }

    [Fact]
    public async Task A_room_its_owner_deleted_is_not_built_a_second_time()
    {
        var file = await FileAsync(LAMP);

        await InstallAsync("1.0.0", ("lobby", file));

        var built = Rooms().Single(x => x.Id != SOURCE).Id;

        await using (var db = await _copies.World.Db.CreateDbContextAsync(Ct))
        {
            await db.Furnitures.Where(x => x.RoomEntityId == built).ExecuteDeleteAsync(Ct);
            await db.Rooms.Where(x => x.Id == built).ExecuteDeleteAsync(Ct);
        }

        Outcomes(await InstallAsync("1.1.0", ("lobby", file))).Should().Equal(("lobby", Removed));
        Rooms().Select(x => x.Id).Should().Equal(SOURCE);
    }

    [Fact]
    public async Task A_room_waits_for_the_furni_the_hotel_lacks_and_is_built_as_they_arrive()
    {
        var file = await FileAsync(CHAIR);

        var install = await InstallAsync("1.0.0", ("lobby", file));
        var waiting = install.Content!.Sections.Single().Items.Single();

        waiting.Outcome.Should().Be(Waiting);
        waiting.Missing.Should().Equal(ContentNames.Furni(CHAIR));
        Rooms().Select(x => x.Id).Should().Equal(SOURCE);

        // Another furni arrives: not what the room waits for.
        _copies.Define("pack_table");
        await _content.ArrivedAsync([ContentNames.Furni("pack_table")], Ct);

        Rooms().Select(x => x.Id).Should().Equal(SOURCE);

        _copies.Define(CHAIR);
        await _content.ArrivedAsync([ContentNames.Furni(CHAIR)], Ct);

        var room = Rooms().Should().ContainSingle(x => x.Id != SOURCE).Subject;

        room.PlayerEntityId.Should().Be(RoomCopyWorld.OWNER);
        FurniOf(room.Id).Should().ContainSingle();
        (await LedgerAsync()).Should().Equal(("lobby", Given));

        // What arrives after it is built builds no second room.
        await _content.ArrivedAsync([ContentNames.Furni(CHAIR)], Ct);

        Rooms().Should().HaveCount(2);
    }

    [Fact]
    public async Task Staff_may_have_a_room_built_without_the_furni_the_hotel_lacks()
    {
        var file = await FileAsync(CHAIR);

        var install = await InstallAsync(
            "1.0.0",
            new PluginContentOptions(STAFF) { RoomsWithoutMissingFurni = true },
            ("lobby", file)
        );

        Outcomes(install).Should().Equal(("lobby", Given));

        var room = Rooms().Should().ContainSingle(x => x.Id != SOURCE).Subject;

        FurniOf(room.Id).Should().BeEmpty("the hotel has no such furni to put in it");
    }

    [Fact]
    public async Task The_rooms_go_to_the_player_staff_name_and_a_room_that_waited_goes_to_them_too()
    {
        var install = await InstallAsync(
            "1.0.0",
            new PluginContentOptions(STAFF) { RoomOwner = " Builder " },
            ("now", await FileAsync(LAMP)),
            ("later", await FileAsync(CHAIR))
        );

        Outcomes(install).Should().Equal(("later", Waiting), ("now", Given));
        install.Content!.RoomOwner.Should().Be("Builder");
        (await _content.LedgerAsync(KEY, Ct)).RoomOwner.Should().Be("Builder");

        // Nobody names an owner as the furni arrives: the room goes where the others went.
        _copies.Define(CHAIR);
        await _content.ArrivedAsync([ContentNames.Furni(CHAIR)], Ct);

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
            new PluginContentOptions(STAFF) { RoomOwner = "nobody" },
            ("lobby", file)
        );
        var refused = install.Content!.Sections.Single().Items.Single();

        refused.Outcome.Should().Be(Refused);
        refused.Reason.Should().Be("There is no player called nobody.");
        Rooms().Select(x => x.Id).Should().Equal(SOURCE);

        var retry = await RetryAsync(new PluginContentOptions(STAFF) { RoomOwner = string.Empty });

        Outcomes(retry).Should().Equal(("lobby", Given));
        retry.Content!.RoomOwner.Should().BeNull();
        Rooms()
            .Single(x => x.Id != SOURCE)
            .PlayerEntityId.Should()
            .Be(RoomCopyWorld.OWNER, "nobody is named any more");
    }

    [Fact]
    public async Task A_hotel_whose_owner_has_not_signed_up_is_asked_whose_the_rooms_become()
    {
        _owner.Player = null;

        var install = await InstallAsync("1.0.0", ("lobby", await FileAsync(LAMP)));
        var refused = install.Content!.Sections.Single().Items.Single();

        refused.Outcome.Should().Be(Refused);
        refused.Reason.Should().Contain("say whose rooms these become");
        Rooms().Select(x => x.Id).Should().Equal(SOURCE);

        Outcomes(await RetryAsync(new PluginContentOptions(STAFF) { RoomOwner = "builder" }))
            .Should()
            .Equal(("lobby", Given));
        Rooms().Single(x => x.Id != SOURCE).PlayerEntityId.Should().Be(RoomCopyWorld.BUILDER);
    }

    [Fact]
    public async Task A_plan_builds_nothing_and_says_what_installing_would_do()
    {
        var file = await FileAsync(LAMP);

        Outcomes(await PlanAsync(("lobby", file))).Should().Equal(("lobby", Given));
        Rooms().Select(x => x.Id).Should().Equal(SOURCE);

        _copies.CanCreate = false;

        var full = (await PlanAsync(("lobby", file))).Content!.Sections.Single().Items.Single();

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
        var section = install.Content!.Sections.Single();

        section.Faults.Should().ContainSingle().Which.Item.Should().Be("broken.json");
        section
            .Items.Select(x => (x.Key, x.Outcome))
            .Should()
            .Equal(("lobby", Given), ("other", Refused));
        section.Items.Single(x => x.Key == "other").Reason.Should().NotBeNullOrWhiteSpace();
        Rooms().Should().HaveCount(2);
    }

    [Fact]
    public async Task Uninstalling_a_plugin_with_its_data_deleted_keeps_the_rooms_it_built()
    {
        await InstallAsync("1.0.0", ("lobby", await FileAsync(LAMP)));

        var built = Rooms().Single(x => x.Id != SOURCE).Id;
        var result = await _plugins.UninstallAsync(KEY, PluginUninstallMode.DeleteData, STAFF, Ct);

        result!.Ok.Should().BeTrue(result.Message);
        Rooms().Select(x => x.Id).Should().Equal(SOURCE, built);
        FurniOf(built).Should().ContainSingle();
        (await LedgerAsync()).Should().BeEmpty("the plugin is gone, and the room is its owner's");
    }

    [Fact]
    public async Task A_new_plugin_takes_the_hotels_rooms_by_their_id_and_another_hotel_builds_them()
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

        var files = await _content.ExportAsync(
            [new ContentSelection(RoomContentSection.NAME, ["1"])],
            Ct
        );
        var (path, bytes) = files.Should().ContainSingle().Subject;

        path.Should().Be("content/rooms/1.json");

        var copy = JsonSerializer.Deserialize<RoomCopy>(bytes, JsonSerializerOptions.Web)!;

        copy.Format.Should().Be(RoomCopy.FORMAT);
        copy.Room!.CategoryName.Should().Be("Wired");

        // Rooms are never listed, so none can be taken whole; nor one the hotel has not.
        (await Awaiting(() => _content.ExportAsync([new(RoomContentSection.NAME, null)], Ct)))
            .Should()
            .Contain("one by one");
        (await Awaiting(() => _content.ExportAsync([new(RoomContentSection.NAME, ["999"])], Ct)))
            .Should()
            .Contain("no 999");

        await InstallAsync("1.0.0", ("1", Encoding.UTF8.GetString(bytes)));

        var room = Rooms().Should().ContainSingle(x => x.Id != SOURCE).Subject;

        room.NavigatorCategoryEntityId.Should()
            .Be(RoomCopyWorld.CATEGORY, "the hotel has a category of that name");
        FurniOf(room.Id).Should().ContainSingle();
    }

    /// <summary>
    /// A room file as Make a plugin writes it: the hotel's room <see cref="SOURCE"/> with one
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

    private Task<PluginActionResult> InstallAsync(
        string version,
        params (string Key, string File)[] rooms
    ) => InstallAsync(version, new PluginContentOptions(STAFF), rooms);

    private async Task<PluginActionResult> InstallAsync(
        string version,
        PluginContentOptions options,
        params (string Key, string File)[] rooms
    )
    {
        await using var package = new MemoryStream(Package(version, rooms));
        var result = await _plugins.InstallAsync(package, _ => null, options, Ct);

        result.Ok.Should().BeTrue(result.Message);

        return result;
    }

    private async Task<PluginActionResult> PlanAsync(params (string Key, string File)[] rooms)
    {
        await using var package = new MemoryStream(Package("1.0.0", rooms));
        var result = await _plugins.PlanInstallAsync(
            package,
            _ => null,
            new PluginContentOptions(STAFF),
            Ct
        );

        result.Ok.Should().BeTrue(result.Message);

        return result;
    }

    private async Task<PluginActionResult> RetryAsync(PluginContentOptions? options = null)
    {
        var result = (
            await _plugins.InstallContentAsync(
                KEY,
                _ => null,
                options ?? new PluginContentOptions(STAFF),
                dryRun: false,
                Ct
            )
        )!;

        result.Ok.Should().BeTrue(result.Message);

        return result;
    }

    private static byte[] Package(string version, (string Key, string File)[] rooms) =>
        PluginPackages.Zip(
            KEY,
            version,
            [.. rooms.Select(x => ($"content/{RoomContentSection.NAME}/{x.Key}.json", x.File))]
        );

    private static (string Key, PluginContentOutcome Outcome)[] Outcomes(
        PluginActionResult result
    ) => [.. result.Content!.Sections.Single().Items.Select(x => (x.Key, x.Outcome))];

    /// <summary>What the ledger holds of the plugin's rooms: each under what it last became.</summary>
    private async Task<(string Key, PluginContentOutcome Outcome)[]> LedgerAsync() =>
        [
            .. (await _content.LedgerAsync(KEY, Ct))
                .Sections.SelectMany(x => x.Items)
                .Select(x => (x.Key, x.Outcome)),
        ];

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

    /// <summary>The hotel's owner, when they have signed up.</summary>
    private sealed class HotelOwner : IOwnerBootstrap
    {
        public PlayerId? Player { get; set; }

        public Task<PlayerId?> FindOwnerAsync(CancellationToken ct) => Task.FromResult(Player);

        public Task<bool> PlayerCreatedAsync(PlayerId player, string name, CancellationToken ct) =>
            Task.FromResult(false);

        public Task<bool> DiscordLinkedAsync(
            PlayerId player,
            string discordId,
            CancellationToken ct
        ) => Task.FromResult(false);
    }
}
