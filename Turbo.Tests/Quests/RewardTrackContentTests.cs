using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Orleans;
using Turbo.Achievements;
using Turbo.Achievements.Configuration;
using Turbo.Admin.Commands;
using Turbo.Admin.Content;
using Turbo.Admin.Content.Sections;
using Turbo.Database.Entities.Players;
using Turbo.Database.Entities.Quests;
using Turbo.Plugins;
using Turbo.Plugins.Configuration;
using Turbo.Plugins.Content;
using Turbo.Plugins.Data;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Furniture.Snapshots;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Players;
using Turbo.Primitives.Players.Enums;
using Turbo.Primitives.Plugins;
using Turbo.Primitives.Plugins.Content;
using Turbo.Primitives.Plugins.Enums;
using Turbo.Primitives.Quests.Enums;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Runtime.AssemblyProcessing;
using Turbo.Tests.Support;
using Xunit;
using static Turbo.Primitives.Plugins.Enums.PluginContentOutcome;

namespace Turbo.Tests.Quests;

/// <summary>
/// Reward tracks in a plugin's content (<c>docs/packs.md</c>), over the real plugin manager,
/// ledger, store and the panel's editor: a track is installed whole, names its furni prizes by
/// classname and waits for the furni the hotel lacks, is refused alone when the rules refuse
/// it, and stays when its plugin goes while players are on it.
/// </summary>
public sealed class RewardTrackContentTests : IDisposable
{
    private const string KEY = "trackpack";
    private const string TRACK = "habboween2026";
    private const string CHAIR = "hween_c26_chair";
    private const string DRAGON = "rare_dragon";

    private static readonly PlayerId STAFF = new(3);

    private readonly SqliteDb _db = new();
    private readonly Fakes _fakes = new();
    private readonly List<FurnitureDefinitionSnapshot> _furni = [];
    private readonly string _folder = Path.Combine(
        Path.GetTempPath(),
        "turbo-track-content-" + Guid.NewGuid().ToString("N")
    );
    private readonly RewardTrackStore _store;
    private readonly AdminRewardTracks _tracks;
    private readonly PluginAdministration _plugins;
    private readonly PluginContent _content;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public RewardTrackContentTests()
    {
        Directory.CreateDirectory(_folder);

        _fakes.Handlers[nameof(ISessionGateway.GetOnlinePlayerIds)] = _ =>
            (IReadOnlyCollection<PlayerId>)[];
        _fakes.Handlers[nameof(IFurnitureDefinitionProvider.TryGetDefinition)] = call =>
            _furni.FirstOrDefault(x => x.Id == (int)call.Args[0]!);
        _fakes.Handlers[nameof(IFurnitureDefinitionProvider.TryGetDefinitionBySprite)] = call =>
            _furni.FirstOrDefault(x =>
                x.ProductType == (ProductType)call.Args[0]! && x.SpriteId == (int)call.Args[1]!
            );
        _fakes.Handlers[nameof(IFurnitureDefinitionProvider.TryGetDefinitionByName)] = call =>
            _furni.FirstOrDefault(x => x.Name == (string)call.Args[0]!);

        var definitions = _fakes.Create<IFurnitureDefinitionProvider>();

        _store = new(
            _db,
            Options.Create(new RewardTrackConfig()),
            NullLogger<RewardTrackStore>.Instance
        );
        _tracks = new(
            _store,
            definitions,
            _fakes.Create<ISessionGateway>(),
            _fakes.Create<IGrainFactory>(),
            _db,
            new AdminActionLog(_db, NullLogger<AdminActionLog>.Instance),
            TimeProvider.System,
            NullLogger<AdminRewardTracks>.Instance
        );

        var ledger = new PluginContentLedger(_db);
        var host = new ServiceCollection()
            .AddSingleton<IContentSection>(
                new RewardTrackContentSection(_tracks, _store, definitions)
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
            _db,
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

    public void Dispose()
    {
        _db.Dispose();

        if (Directory.Exists(_folder))
            Directory.Delete(_folder, recursive: true);
    }

    [Fact]
    public async Task A_track_is_installed_whole_naming_the_hotels_furni_and_installing_again_changes_nothing()
    {
        // The hotel's numbers are its own: the chair is 4007 to the client here, whatever it is
        // where the pack was made.
        HotelHas(Furni(7, CHAIR), Furni(12, DRAGON));

        Outcomes(await InstallAsync("1.0.0", Track())).Should().Equal((TRACK, Given));

        var track = _store.Tracks.Should().ContainSingle().Subject;

        track.Theme.Should().Be("red");
        track.Enabled.Should().BeTrue("a pack that says nothing of it brings a track that is on");
        track.Premium.Should().BeEquivalentTo(new { TaskPointsBoost = 1.2, CostDiamonds = 75 });
        track
            .Tasks.Select(x => (x.Id, x.ActionType, Levels: x.Levels.Count))
            .Should()
            .Equal(("start_campaign", "CUSTOM_WIRED_ACTION", 1), ("pet_visit", "PET_RESPECT", 2));
        track
            .Prizes.Select(x =>
                (x.Id, x.ProductType, x.RewardTypeId, x.FurnitureDefinitionId, x.Amount)
            )
            .Should()
            .Equal(
                ("free1", ProductDisplayType.Habbicon, "72", null, 1),
                ("badge", ProductDisplayType.Badge, "DAD18", null, 1),
                ("chair", ProductDisplayType.FloorItem, "4007", null, 2),
                ("dragon", ProductDisplayType.FloorItem, "4007", 12, 1)
            );

        await using (var db = await _db.CreateDbContextAsync(Ct))
            (await db.CommandLogs.AsNoTracking().ToListAsync(Ct))
                .Select(x => (x.Command, x.Arguments, x.Source, x.PlayerEntityId))
                .Should()
                .Equal(
                    (
                        AdminRewardTracks.COMMAND,
                        $"save {TRACK} for {KEY}",
                        AdminActionLog.PLUGIN_SOURCE,
                        STAFF.Value
                    )
                );

        // The same track again, and a later version that says the same: nothing is written.
        Outcomes(await RetryAsync()).Should().Equal((TRACK, Unchanged));
        Outcomes(await InstallAsync("1.1.0", Track())).Should().Equal((TRACK, Unchanged));

        // A later version that changes it is written over the track the plugin gave.
        Outcomes(await InstallAsync("1.2.0", Track(theme: "blue")))
            .Should()
            .Equal((TRACK, Updated));
        _store.Tracks.Should().ContainSingle().Which.Theme.Should().Be("blue");
    }

    [Fact]
    public async Task A_track_waits_for_the_furni_its_prizes_name_and_is_given_as_the_last_arrives()
    {
        var waiting = await InstallAsync("1.0.0", Track());
        var item = waiting.Content!.Sections.Single().Items.Single();

        item.Outcome.Should().Be(Waiting);
        item.Missing.Should().Equal(ContentNames.Furni(CHAIR), ContentNames.Furni(DRAGON));
        _store.Tracks.Should().BeEmpty("a prize can neither be drawn nor given without its furni");

        HotelHas(Furni(7, CHAIR));
        await _content.ArrivedAsync([ContentNames.Furni(CHAIR)], Ct);

        (await LedgerAsync()).Should().Equal((TRACK, Waiting));

        HotelHas(Furni(7, CHAIR), Furni(12, DRAGON));
        await _content.ArrivedAsync([ContentNames.Furni(DRAGON)], Ct);

        (await LedgerAsync()).Should().Equal((TRACK, Given));
        _store.Tracks.Should().ContainSingle().Which.Id.Should().Be(TRACK);
    }

    [Fact]
    public async Task A_plan_saves_nothing_and_a_track_the_rules_refuse_is_refused_alone()
    {
        HotelHas(Furni(7, CHAIR), Furni(12, DRAGON));

        // Levels count up: one that does not is the rules' to refuse, as on the panel.
        var broken = Track(
            "summer2027",
            levels: "[{ \"requiredCount\": 3, \"points\": 10 }, { \"requiredCount\": 1, \"points\": 20 }]"
        );

        await using (var package = new MemoryStream(Package("1.0.0", Track(), broken)))
        {
            var plan = await _plugins.PlanInstallAsync(
                package,
                _ => null,
                new PluginContentOptions(STAFF),
                Ct
            );

            Outcomes(plan).Should().Equal((TRACK, Given), ("summer2027", Refused));
        }

        _store.Tracks.Should().BeEmpty();

        var installed = await InstallAsync("1.0.0", Track(), broken);

        Outcomes(installed).Should().Equal((TRACK, Given), ("summer2027", Refused));
        installed
            .Content!.Sections.Single()
            .Items[1]
            .Reason.Should()
            .Contain("levels must count up");
        _store.Tracks.Select(x => x.Id).Should().Equal(TRACK);
    }

    [Fact]
    public async Task A_furni_prize_of_the_other_kind_or_naming_none_is_refused_with_why()
    {
        HotelHas(Furni(7, CHAIR, ProductType.Wall), Furni(12, DRAGON));

        var wrongKind = await InstallAsync("1.0.0", Track());

        wrongKind
            .Content!.Sections.Single()
            .Items.Single()
            .Should()
            .BeEquivalentTo(
                new
                {
                    Outcome = Refused,
                    Reason = $"Prize chair: the hotel has no floor furni called {CHAIR}.",
                }
            );
        _store.Tracks.Should().BeEmpty();
    }

    [Fact]
    public async Task What_a_hotel_packages_another_installs_under_its_own_furni_numbers()
    {
        HotelHas(Furni(7, CHAIR), Furni(12, DRAGON));
        await InstallAsync("1.0.0", Track());

        var files = await _content.ExportAsync(
            [new ContentSelection(RewardTrackContentSection.NAME, null)],
            Ct
        );
        var (path, bytes) = files.Should().ContainSingle().Subject;

        path.Should().Be("content/reward-tracks.json");

        var prizes = JsonDocument
            .Parse(bytes)
            .RootElement[0]
            .GetProperty("prizes")
            .EnumerateArray()
            .Select(x =>
                (
                    Type: x.GetProperty("type").GetString(),
                    Reward: x.GetProperty("reward").GetString(),
                    Gives: x.TryGetProperty("gives", out var gives) ? gives.GetString() : null
                )
            );

        prizes
            .Should()
            .Equal(
                ("Habbicon", "72", null),
                ("Badge", "DAD18", null),
                ("FloorItem", CHAIR, null),
                ("FloorItem", CHAIR, DRAGON)
            );

        // Another hotel has the same furni under other numbers.
        (await _plugins.UninstallAsync(KEY, PluginUninstallMode.DeleteData, STAFF, Ct))!
            .Ok.Should()
            .BeTrue();
        _store.Tracks.Should().BeEmpty("nobody was on the track, so it went with its plugin");
        HotelHas(Furni(31, CHAIR), Furni(32, DRAGON));

        await using var package = new MemoryStream(
            PluginPackages.Zip(KEY, "2.0.0", (path, Encoding.UTF8.GetString(bytes)))
        );
        var result = await _plugins.InstallAsync(
            package,
            _ => null,
            new PluginContentOptions(STAFF),
            Ct
        );

        Outcomes(result).Should().Equal((TRACK, Given));
        _store
            .Tracks.Single()
            .Prizes.Where(x => x.ProductType == ProductDisplayType.FloorItem)
            .Select(x => (x.RewardTypeId, x.FurnitureDefinitionId))
            .Should()
            .Equal(("4031", null), ("4031", 32));
    }

    /// <summary>
    /// A hotel made before its tracks came from a pack has Habbo's two already, and one that had
    /// no furniture then has furni prizes that name none. The pack leaves such a track alone
    /// until staff have it replace the hotel's.
    /// </summary>
    [Fact]
    public async Task A_track_the_hotel_has_already_is_kept_until_staff_have_the_pack_replace_it()
    {
        HotelHas(Furni(7, CHAIR), Furni(12, DRAGON));
        await _tracks.SaveAsync(
            STAFF,
            new()
            {
                Id = TRACK,
                Theme = "red",
                Prizes =
                [
                    new()
                    {
                        Id = "chair",
                        RequiredPoints = 300,
                        ProductType = ProductDisplayType.FloorItem,
                        RewardTypeId = "0",
                    },
                ],
            },
            Ct
        );

        Outcomes(await InstallAsync("1.0.0", Track())).Should().Equal((TRACK, Kept));
        _store.Tracks.Single().Prizes.Should().ContainSingle();

        Outcomes(await RetryAsync(new PluginContentOptions(STAFF, Overwrite: true)))
            .Should()
            .Equal((TRACK, Updated));
        _store
            .Tracks.Single()
            .Prizes.Select(x => (x.Id, x.RewardTypeId))
            .Should()
            .Equal(("free1", "72"), ("badge", "DAD18"), ("chair", "4007"), ("dragon", "4007"));
    }

    [Fact]
    public async Task A_track_players_are_on_stays_when_its_plugin_goes_and_one_nobody_is_on_goes_with_it()
    {
        HotelHas(Furni(7, CHAIR), Furni(12, DRAGON));
        await InstallAsync("1.0.0", Track(), Track("summer2027"), Track("winter2027"));

        _db.Insert(
            new PlayerEntity
            {
                Id = 20,
                Name = "Alice",
                Figure = "hd-180-1",
                Gender = AvatarGenderType.Female,
                PlayerStatus = PlayerStatusType.Offline,
            }
        );
        _db.Insert(On(1, TRACK, points: 40, premium: false));
        _db.Insert(On(2, "summer2027", points: 0, premium: true));
        // Sent the track and never counted a thing on it: nobody is on that one.
        _db.Insert(On(3, "winter2027", points: 0, premium: false));

        var plan = (await _plugins.PlanUninstallAsync(KEY, Ct))!;

        plan.Data.Where(x => x.Kind == PluginDataKind.Content)
            .Select(x => (x.Name, x.Count, x.Detail))
            .Should()
            .Equal(("Reward tracks", 1L, "Stay: 2 in use."));
        _store.Tracks.Should().HaveCount(3, "a plan takes nothing back");

        var result = await _plugins.UninstallAsync(KEY, PluginUninstallMode.DeleteData, STAFF, Ct);

        result!.Ok.Should().BeTrue(result.Message);
        _store.Tracks.Select(x => x.Id).Should().Equal(TRACK, "summer2027");

        await using var db = await _db.CreateDbContextAsync(Ct);
        (await db.CommandLogs.AsNoTracking().OrderBy(x => x.Id).LastAsync(Ct))
            .Arguments.Should()
            .Be($"delete winter2027 for {KEY}");
    }

    private static PlayerRewardTrackEntity On(int id, string track, int points, bool premium) =>
        new()
        {
            Id = id,
            PlayerEntityId = 20,
            TrackId = track,
            Points = points,
            Premium = premium,
        };

    /// <summary>A furni of the hotel's, whose sprite id is its definition id and 4000: two numbers never to mix up.</summary>
    private static FurnitureDefinitionSnapshot Furni(
        int id,
        string name,
        ProductType type = ProductType.Floor
    ) =>
        (
            (FurnitureDefinitionSnapshot)
                RuntimeHelpers.GetUninitializedObject(typeof(FurnitureDefinitionSnapshot))
        ) with
        {
            Id = id,
            SpriteId = 4000 + id,
            Name = name,
            ProductType = type,
        };

    private void HotelHas(params FurnitureDefinitionSnapshot[] furni)
    {
        _furni.Clear();
        _furni.AddRange(furni);
    }

    /// <summary>
    /// A track as a pack holds it: a premium, two tasks, and a Habbicon, a badge, a furni and a
    /// furni that gives another than it draws. What it leaves out has the track's default.
    /// </summary>
    private static string Track(
        string id = TRACK,
        string theme = "red",
        string levels =
            "[{ \"requiredCount\": 1, \"points\": 20 }, { \"requiredCount\": 5, \"points\": 40, \"premium\": true }]"
    ) => $$"""
        {
          "id": "{{id}}",
          "theme": "{{theme}}",
          "premium": { "taskPointsBoost": 1.2, "costCredits": 75, "costDiamonds": 75 },
          "tasks": [
            { "id": "start_campaign", "actionType": "CUSTOM_WIRED_ACTION", "levels": [{ "requiredCount": 1, "points": 100 }] },
            { "id": "pet_visit", "actionType": "PET_RESPECT", "levels": {{levels}} }
          ],
          "prizes": [
            { "id": "free1", "requiredPoints": 100, "type": "Habbicon", "reward": "72" },
            { "id": "badge", "requiredPoints": 200, "type": "Badge", "reward": "DAD18" },
            { "id": "chair", "requiredPoints": 300, "type": "FloorItem", "reward": "{{CHAIR}}", "amount": 2, "premium": true },
            { "id": "dragon", "requiredPoints": 400, "type": "FloorItem", "reward": "{{CHAIR}}", "gives": "{{DRAGON}}" }
          ]
        }
        """;

    private async Task<PluginActionResult> InstallAsync(string version, params string[] tracks)
    {
        await using var package = new MemoryStream(Package(version, tracks));
        var result = await _plugins.InstallAsync(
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

    private static byte[] Package(string version, params string[] tracks) =>
        PluginPackages.Zip(
            KEY,
            version,
            ($"content/{RewardTrackContentSection.NAME}.json", $"[{string.Join(",", tracks)}]")
        );

    private static (string Key, PluginContentOutcome Outcome)[] Outcomes(
        PluginActionResult result
    ) => [.. result.Content!.Sections.Single().Items.Select(x => (x.Key, x.Outcome))];

    /// <summary>What the ledger holds of the plugin's tracks: each under what it last became.</summary>
    private async Task<(string Key, PluginContentOutcome Outcome)[]> LedgerAsync() =>
        [
            .. (await _content.LedgerAsync(KEY, Ct))
                .Sections.SelectMany(x => x.Items)
                .Select(x => (x.Key, x.Outcome)),
        ];
}
