using System.Collections.Immutable;
using Microsoft.Extensions.Options;
using Turbo.Achievements;
using Turbo.Achievements.Configuration;
using Turbo.Achievements.Content;
using Turbo.Packs.Installing;
using Turbo.Primitives.Achievements;
using Turbo.Primitives.Packs;
using Turbo.Primitives.Players.Providers;
using Turbo.Primitives.Players.Wallet;
using Turbo.Primitives.Texts;

namespace Turbo.Tests.Support;

/// <summary>
/// A hotel's achievement catalog over a relational database, with the achievements content
/// section and the hotel's packs over it. The hotel has the texts in
/// <see cref="Texts"/>, the currencies in <see cref="Currencies"/> and a badge image for each
/// code given to <see cref="AddBadges"/>: a test adds to them as staff would, between installs.
/// </summary>
internal sealed class AchievementHotel : IDisposable
{
    private readonly SqliteDb _db = new();
    private readonly Fakes _fakes = new();
    private readonly string _folder = Path.Combine(
        Path.GetTempPath(),
        "turbo-achievement-hotel-" + Guid.NewGuid().ToString("N")
    );
    private readonly PackHarness _packs;

    public AchievementHotel()
    {
        Directory.CreateDirectory(Badges);
        HotelTextFakes.Use(_fakes, key => Texts.GetValueOrDefault(key));
        _fakes.Handlers[nameof(ICurrencyTypeProvider.TryGetCurrencyTypeId)] = call =>
        {
            var has = Currencies.Contains((CurrencyKind)call.Args[0]!);

            // The out argument is written either way.
            call.Args[1] = has ? 1 : 0;

            return has;
        };

        Catalog = new AchievementCatalog(
            _db,
            _fakes.Create<ICurrencyTypeProvider>(),
            Options.Create(new AchievementConfig { BadgeAssetDirectory = Badges }),
            _fakes.Create<IHotelTextProvider>()
        );
        Section = new AchievementContentSection(Catalog);
        _packs = new PackHarness(_db, Section);
    }

    public SqliteDb Db => _db;

    public AchievementCatalog Catalog { get; }

    public AchievementContentSection Section { get; }

    public Dictionary<string, string> Texts { get; } = new(StringComparer.Ordinal);

    public HashSet<CurrencyKind> Currencies { get; } = [];

    private string Badges => Path.Combine(_folder, "badges");

    public void Dispose()
    {
        _packs.Dispose();
        _db.Dispose();

        if (Directory.Exists(_folder))
            Directory.Delete(_folder, recursive: true);
    }

    /// <summary>Puts a badge image where the hotel keeps them, for each of these codes.</summary>
    public void AddBadges(params string[] codes)
    {
        foreach (var code in codes)
            File.WriteAllBytes(Path.Combine(Badges, code + ".png"), []);
    }

    /// <summary>
    /// Gives the hotel a name and a description for the badges of this base (<c>ACH_Login</c>
    /// covers <c>ACH_Login1</c>, <c>ACH_Login2</c>...).
    /// </summary>
    public void AddBadgeTexts(params string[] badgeBases)
    {
        foreach (var badgeBase in badgeBases)
        {
            Texts["badge_name_" + badgeBase] = "Badge";
            Texts["badge_desc_" + badgeBase] = "Earned %limit% times.";
        }
    }

    /// <summary>
    /// Staff install a pack of achievements at a version, its <c>content/achievements.json</c>
    /// being <paramref name="achievements"/>; <paramref name="take"/> names one the hotel has of
    /// its own that they let the pack replace.
    /// </summary>
    public async Task<PackReport> InstallAsync(
        string achievements,
        string version = "1.0.0",
        string? take = null
    ) =>
        (
            await _packs.InstallAsync(
                Package(achievements, version),
                take is null ? null : PackHarness.Choose(Section.Name, (take, true))
            )
        ).Report!;

    /// <summary>What <see cref="InstallAsync"/> would do, with nothing written.</summary>
    public async Task<PackReport> PlanAsync(string achievements) =>
        (await _packs.PlanAsync(Package(achievements, "1.0.0"))).Report!;

    /// <summary>The latest revision of every definition the hotel has, by id.</summary>
    public async Task<ImmutableArray<AchievementDefinition>> StoredAsync(CancellationToken ct) =>
        [.. (await Catalog.StoredAsync(ct)).OrderBy(x => x.Id)];

    private byte[] Package(string achievements, string version) =>
        PackHarness.Zip(
            PackHarness.KEY,
            version,
            ($"{PackStore.CONTENT}/{Section.Name}.json", achievements)
        );
}
