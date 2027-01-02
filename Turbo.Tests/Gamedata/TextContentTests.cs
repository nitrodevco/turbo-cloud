using System.Text;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Turbo.Achievements;
using Turbo.Achievements.Configuration;
using Turbo.Achievements.Content;
using Turbo.Database.Entities.Gamedata;
using Turbo.Gamedata;
using Turbo.Gamedata.Configuration;
using Turbo.Gamedata.Texts;
using Turbo.Habbo.Files;
using Turbo.Primitives.Gamedata;
using Turbo.Primitives.Packs;
using Turbo.Primitives.Packs.Enums;
using Turbo.Primitives.Players.Providers;
using Turbo.Tests.Support;
using Xunit;
using static Turbo.Primitives.Packs.Enums.PackOutcome;
using static Turbo.Tests.Support.PackHarness;

namespace Turbo.Tests.Gamedata;

/// <summary>
/// The texts a pack brings (<c>docs/packs.md</c>), over the real text service: saved as one
/// change set, beside Habbo's and the hotel's own, and there for the achievements of the same
/// pack that wait for their badges' names.
/// </summary>
public sealed class TextContentTests : IDisposable
{
    private readonly SqliteDb _db = new();
    private readonly Fakes _fakes = new();
    private readonly string _badges = Path.Combine(
        Path.GetTempPath(),
        "turbo-text-content-" + Guid.NewGuid().ToString("N")
    );
    private readonly GamedataTextService _texts;
    private readonly PackHarness _packs;

    public TextContentTests()
    {
        Directory.CreateDirectory(_badges);

        var config = Options.Create(new GamedataConfig());
        var hotelTexts = new HotelTextProvider(_db, config, TimeProvider.System);

        _fakes.Handlers[nameof(ICurrencyTypeProvider.TryGetCurrencyTypeId)] = call =>
        {
            call.Args[1] = 1;

            return true;
        };
        _texts = new GamedataTextService(
            _db,
            config,
            _fakes.Create<IGamedataFileService>(),
            new GamedataWriteLock(),
            TimeProvider.System,
            hotelTexts,
            NullLogger<GamedataTextService>.Instance
        );
        _packs = new PackHarness(
            _db,
            new TextContentSection(_texts),
            new AchievementContentSection(
                new AchievementCatalog(
                    _db,
                    _fakes.Create<ICurrencyTypeProvider>(),
                    Options.Create(new AchievementConfig { BadgeAssetDirectory = _badges }),
                    hotelTexts
                )
            )
        );
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _packs.Dispose();
        _db.Dispose();
        Directory.Delete(_badges, recursive: true);
    }

    [Fact]
    public async Task A_packs_texts_are_saved_as_one_change_and_one_the_clients_file_cant_hold_is_refused_alone()
    {
        await HabbosAsync("catalog.title=Shop\n");

        var result = await _packs.InstallAsync(
            Texts(
                "1.0.0",
                """
                [
                  { "key": "pack.title", "value": "Thrones" },
                  { "key": " pack.note ", "value": "Sit down." },
                  { "key": "pack=bad", "value": "No" },
                  { "key": "catalog.title", "value": "Throne shop" },
                  { "value": "nameless" }
                ]
                """
            )
        );

        // Habbo's text is the hotel's already, so whether it changes is staff's to say.
        Outcomes(result)
            .Should()
            .Equal(
                ("pack.title", Given),
                ("pack.note", Given),
                ("pack=bad", Refused),
                ("catalog.title", Kept)
            );
        result.Report!.Sections[0].Faults.Select(x => x.Why).Should().Equal("It has no key.");
        (await ValuesAsync())
            .Should()
            .BeEquivalentTo(
                new Dictionary<string, string>
                {
                    ["pack.title"] = "Thrones",
                    ["pack.note"] = "Sit down.",
                    ["catalog.title"] = "Shop",
                }
            );
        (await HistoryAsync()).Should().HaveCount(2).And.EndWith("2 texts from the pack pack");
    }

    [Fact]
    public async Task A_newer_pack_changes_its_texts_over_what_staff_wrote_unless_they_keep_theirs()
    {
        await _packs.InstallAsync(
            Texts("1.0.0", """[{ "key": "a", "value": "1" }, { "key": "b", "value": "1" }]""")
        );
        await _texts.SaveAsync("a", "staff's", STAFF, Ct);
        await _texts.SaveAsync("b", "staff's", STAFF, Ct);

        var update = Texts(
            "1.1.0",
            """[{ "key": "a", "value": "2" }, { "key": "b", "value": "2" }]"""
        );

        (await _packs.PlanAsync(update))
            .Report!.Sections.Single()
            .Items.Select(x => x.Conflict)
            .Should()
            .Equal(PackConflict.StaffChanged, PackConflict.StaffChanged);

        Outcomes(await _packs.InstallAsync(update, Choose(TextContentSection.NAME, ("b", false))))
            .Should()
            .Equal(("a", Updated), ("b", Kept));
        (await ValuesAsync())
            .Should()
            .BeEquivalentTo(new Dictionary<string, string> { ["a"] = "2", ["b"] = "staff's" });
    }

    [Fact]
    public async Task A_pack_made_of_the_hotels_texts_has_its_own_and_none_of_Habbos()
    {
        await HabbosAsync("catalog.title=Shop\ncatalog.note=Look\n");
        await _texts.SaveAsync("catalog.note", "Buy", STAFF, Ct);
        await _texts.SaveAsync("hotel.own", "Ours", STAFF, Ct);

        (await _packs.Packs.KeysAsync(TextContentSection.NAME, Ct))!
            .Value.Should()
            .BeEquivalentTo("catalog.note", "hotel.own");
    }

    // The example of docs/achievements.md, as it is written: nothing of it waits for what it brings.
    [Fact]
    public async Task An_achievement_finds_the_badge_names_its_own_pack_brings()
    {
        foreach (var badge in AchievementExamplePack.BADGES)
            await File.WriteAllBytesAsync(Path.Combine(_badges, badge + ".png"), [], Ct);

        var package = Zip(
            KEY,
            "1.0.0",
            ("content/achievements.json", AchievementExamplePack.Achievements),
            ("content/texts.json", AchievementExamplePack.TextsFile)
        );
        var plan = await _packs.PlanAsync(package);

        plan.Report!.Count(Given).Should().Be(7, plan.Message);
        (await ValuesAsync()).Should().BeEmpty("a plan saves nothing");

        var installed = await _packs.InstallAsync(package);

        installed.Report!.Count(Given).Should().Be(7, installed.Message);
        installed.Report.Sections.Select(x => x.Section).Should().Equal("texts", "achievements");
        (await ValuesAsync())["badge_name_ACH_ChristmasRooms"].Should().Be("Christmas Rooms");
    }

    private static byte[] Texts(string version, string texts) =>
        Zip(KEY, version, ($"content/{TextContentSection.NAME}.json", texts));

    /// <summary>Takes in a file of Habbo's texts, as Sync &amp; publish does.</summary>
    private async Task HabbosAsync(string texts)
    {
        var data = Encoding.UTF8.GetBytes(texts);

        _db.Insert(
            new HabboTextVersionEntity
            {
                Id = 1,
                Domain = "com",
                Hash = GamedataBytes.Hash(data),
                Content = GamedataBytes.Compress(data),
                TextCount = ExternalTextsFile.Parse(texts).Count,
                CheckedAt = DateTime.UtcNow,
            }
        );
        await _texts.ImportAsync(1, STAFF, Ct);
    }

    private async Task<Dictionary<string, string>> ValuesAsync()
    {
        await using var db = await _db.CreateDbContextAsync(Ct);

        return await db
            .GamedataTexts.AsNoTracking()
            .ToDictionaryAsync(x => x.Key, x => x.Value, Ct);
    }

    private async Task<List<string>> HistoryAsync()
    {
        await using var db = await _db.CreateDbContextAsync(Ct);

        return await db
            .GamedataChangeSets.AsNoTracking()
            .OrderBy(x => x.Id)
            .Select(x => x.Summary)
            .ToListAsync(Ct);
    }
}
