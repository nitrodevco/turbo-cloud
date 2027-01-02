using System.Runtime.CompilerServices;
using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Orleans;
using Turbo.Achievements;
using Turbo.Achievements.Configuration;
using Turbo.Admin.Commands;
using Turbo.Admin.Content;
using Turbo.Admin.Content.Sections;
using Turbo.Database.Entities.Gamedata;
using Turbo.Database.Entities.Pets;
using Turbo.Gamedata;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Furniture.Snapshots;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Packs;
using Turbo.Primitives.Packs.Enums;
using Turbo.Primitives.Players;
using Turbo.Primitives.Quests.Enums;
using Turbo.Tests.Support;
using Xunit;
using static Turbo.Primitives.Packs.Enums.PackOutcome;

namespace Turbo.Tests.Quests;

/// <summary>
/// Reward tracks in a pack (<c>docs/packs.md</c>), over the real installer, ledger, store and the
/// panel's editor: a track is installed whole, names its furni prizes by classname and waits for
/// the furni the hotel lacks, and is refused alone when the rules refuse it.
/// </summary>
public sealed class RewardTrackContentTests : IDisposable
{
    private const string KEY = "trackpack";
    private const string TRACK = "habboween2026";
    private const string CHAIR = "hween_c26_chair";
    private const string DRAGON = "rare_dragon";

    private static readonly PlayerId STAFF = PackHarness.STAFF;

    private readonly SqliteDb _db = new();
    private readonly Fakes _fakes = new();
    private readonly List<FurnitureDefinitionSnapshot> _furni = [];
    private readonly RewardTrackStore _store;
    private readonly AdminRewardTracks _tracks;
    private readonly PackHarness _packs;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public RewardTrackContentTests()
    {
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
            new AdminActionLog(_db, NullLogger<AdminActionLog>.Instance),
            TimeProvider.System,
            NullLogger<AdminRewardTracks>.Instance
        );

        _packs = new PackHarness(
            _db,
            new RewardTrackContentSection(
                _tracks,
                _store,
                definitions,
                new ContentNumberReader(_db)
            )
        );
    }

    public void Dispose()
    {
        _packs.Dispose();
        _db.Dispose();
    }

    [Fact]
    public async Task A_track_is_installed_whole_naming_the_hotels_furni_and_installing_again_changes_nothing()
    {
        // The hotel's numbers are its own: the chair is 4007 to the client here, whatever it is
        // where the pack was made.
        HotelHas(Furni(7, CHAIR), Furni(12, DRAGON));

        PackHarness.Outcomes(await InstallAsync("1.0.0", Track())).Should().Equal((TRACK, Given));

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
                        AdminActionLog.PACK_SOURCE,
                        STAFF.Value
                    )
                );

        // The same track again, and a later version that says the same: nothing is written.
        PackHarness.Outcomes(await RetryAsync()).Should().Equal((TRACK, Unchanged));
        PackHarness
            .Outcomes(await InstallAsync("1.1.0", Track()))
            .Should()
            .Equal((TRACK, Unchanged));

        // A later version that changes it is written over the track the pack gave.
        PackHarness
            .Outcomes(await InstallAsync("1.2.0", Track(theme: "blue")))
            .Should()
            .Equal((TRACK, Updated));
        _store.Tracks.Should().ContainSingle().Which.Theme.Should().Be("blue");
    }

    [Fact]
    public async Task A_track_waits_for_the_furni_its_prizes_name_and_is_given_as_the_last_arrives()
    {
        var waiting = await InstallAsync("1.0.0", Track());
        var item = waiting.Report!.Sections.Single().Items.Single();

        item.Outcome.Should().Be(Waiting);
        item.Missing.Should().Equal(ContentNames.Furni(CHAIR), ContentNames.Furni(DRAGON));
        _store.Tracks.Should().BeEmpty("a prize can neither be drawn nor given without its furni");

        HotelHas(Furni(7, CHAIR));
        await _packs.Installer.ArrivedAsync([ContentNames.Furni(CHAIR)], Ct);

        (await LedgerAsync()).Should().Equal((TRACK, Waiting));

        HotelHas(Furni(7, CHAIR), Furni(12, DRAGON));
        await _packs.Installer.ArrivedAsync([ContentNames.Furni(DRAGON)], Ct);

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

        var plan = await _packs.PlanAsync(Package("1.0.0", Track(), broken));

        PackHarness.Outcomes(plan).Should().Equal((TRACK, Given), ("summer2027", Refused));
        _store.Tracks.Should().BeEmpty();

        var installed = await InstallAsync("1.0.0", Track(), broken);

        PackHarness.Outcomes(installed).Should().Equal((TRACK, Given), ("summer2027", Refused));
        installed
            .Report!.Sections.Single()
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
            .Report!.Sections.Single()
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

        var files = await _packs.ExportAsync(
            new ContentSelection(RewardTrackContentSection.NAME, null)
        );
        var (path, bytes) = files.Should().ContainSingle().Subject;

        path.Should().Be("content/reward-tracks.json");
        // What its prizes are is in none of this hotel's sections, so the pack says it needs it.
        (await _packs.DraftAsync(RewardTrackContentSection.NAME, TRACK))
            .Named.Should()
            .BeEquivalentTo(
                ContentNames.BadgePicture("DAD18"),
                ContentNames.Furni(CHAIR),
                ContentNames.Furni(DRAGON)
            );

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
        (await _tracks.DeleteAsync(STAFF, TRACK, Ct)).Should().BeTrue();
        HotelHas(Furni(31, CHAIR), Furni(32, DRAGON));

        var result = await _packs.InstallAsync(PackHarness.Zip("other", "2.0.0", (path, bytes)));

        PackHarness.Outcomes(result).Should().Equal((TRACK, Given));
        _store
            .Tracks.Single()
            .Prizes.Where(x => x.ProductType == ProductDisplayType.FloorItem)
            .Select(x => (x.RewardTypeId, x.FurnitureDefinitionId))
            .Should()
            .Equal(("4031", null), ("4031", 32));
    }

    [Fact]
    public async Task A_prize_names_the_packs_effect_pet_and_clothes_and_is_given_under_the_hotels_numbers()
    {
        const string PRIZES = """
            { "id": "neon", "theme": "red", "prizes": [
              { "id": "effect", "requiredPoints": 10, "type": "Effect", "reward": "{neonglow}" },
              { "id": "pet", "requiredPoints": 20, "type": "Pet", "reward": "{dragonfly}", "extraParams": "{dragonfly} 1 D4D4D4" },
              { "id": "bot", "requiredPoints": 30, "type": "Bot", "reward": "bot", "extraParams": "hd-180-1.cc-{neon-jacket}-92" }
            ] }
            """;

        (await InstallAsync("1.0.0", PRIZES))
            .Report!.Sections.Single()
            .Items.Single()
            .Missing.Should()
            .BeEquivalentTo([
                ContentNames.Effect("neonglow"),
                ContentNames.Pet("dragonfly"),
                ContentNames.ClothingPiece("neon-jacket"),
            ]);

        _db.Insert(
            new FigureSetEntity
            {
                Id = 20_001,
                Name = "neon-jacket",
                Type = "cc",
                Gender = "U",
                HiddenLayers = string.Empty,
            }
        );
        _db.Insert(new AvatarEffectEntity { Id = 501, Library = "NeonGlow" });
        _db.Insert(new PetTypeEntity { Id = 101, Library = "dragonfly" });

        PackHarness.Outcomes(await RetryAsync()).Should().Equal(("neon", Given));
        _store
            .Tracks.Single()
            .Prizes.Select(x => (x.RewardTypeId, x.ExtraParams))
            .Should()
            .Equal(("501", string.Empty), ("101", "101 1 D4D4D4"), ("bot", "hd-180-1.cc-20001-92"));
        PackHarness
            .Outcomes(await InstallAsync("1.0.1", PRIZES))
            .Should()
            .Equal(("neon", Unchanged));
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

        PackHarness.Outcomes(await InstallAsync("1.0.0", Track())).Should().Equal((TRACK, Kept));
        _store.Tracks.Single().Prizes.Should().ContainSingle();

        PackHarness
            .Outcomes(
                await RetryAsync(PackHarness.Choose(RewardTrackContentSection.NAME, (TRACK, true)))
            )
            .Should()
            .Equal((TRACK, Updated));
        _store
            .Tracks.Single()
            .Prizes.Select(x => (x.Id, x.RewardTypeId))
            .Should()
            .Equal(("free1", "72"), ("badge", "DAD18"), ("chair", "4007"), ("dragon", "4007"));
    }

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

    private Task<PackResult> InstallAsync(string version, params string[] tracks) =>
        _packs.InstallAsync(Package(version, tracks));

    private Task<PackResult> RetryAsync(PackInstallOptions? options = null) =>
        _packs.InstallAgainAsync(options, KEY);

    private static byte[] Package(string version, params string[] tracks) =>
        PackHarness.Zip(
            KEY,
            version,
            ($"content/{RewardTrackContentSection.NAME}.json", $"[{string.Join(",", tracks)}]")
        );

    private Task<(string Key, PackOutcome Outcome)[]> LedgerAsync() => _packs.LedgerAsync(KEY);
}
