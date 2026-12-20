using System.Collections.Immutable;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Turbo.Achievements;
using Turbo.Achievements.Configuration;
using Turbo.Achievements.Content;
using Turbo.Plugins.Content;
using Turbo.Primitives.Achievements;
using Turbo.Primitives.Players;
using Turbo.Primitives.Players.Providers;
using Turbo.Primitives.Players.Wallet;
using Turbo.Primitives.Plugins.Content;
using Turbo.Primitives.Texts;

namespace Turbo.Tests.Support;

/// <summary>
/// A hotel's achievement catalog over a relational database, with the achievements content
/// section and the installer of plugin content over it. The hotel has the texts in
/// <see cref="Texts"/>, the currencies in <see cref="Currencies"/> and a badge image for each
/// code given to <see cref="AddBadges"/>: a test adds to them as staff would, between installs.
/// </summary>
internal sealed class AchievementHotel : IDisposable
{
    /// <summary>The key of the plugin whose content <see cref="InstallAsync"/> installs.</summary>
    public const string PLUGIN = "pack";

    public static readonly PlayerId STAFF = new(1);

    private readonly SqliteDb _db = new();
    private readonly Fakes _fakes = new();
    private readonly string _folder = Path.Combine(
        Path.GetTempPath(),
        "turbo-achievement-hotel-" + Guid.NewGuid().ToString("N")
    );
    private readonly PluginContent _content;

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
        _content = new PluginContent(
            new ServiceCollection().AddSingleton<IContentSection>(Section).BuildServiceProvider(),
            new PluginContentLedger(_db),
            NullLogger<PluginContent>.Instance
        );
    }

    public SqliteDb Db => _db;

    public AchievementCatalog Catalog { get; }

    public AchievementContentSection Section { get; }

    public Dictionary<string, string> Texts { get; } = new(StringComparer.Ordinal);

    public HashSet<CurrencyKind> Currencies { get; } = [];

    private string Badges => Path.Combine(_folder, "badges");

    private string Pack => Path.Combine(_folder, PLUGIN);

    public void Dispose()
    {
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
    /// Installs the plugin's content, its <c>content/achievements.json</c> being
    /// <paramref name="achievements"/>, as staff installing that version of the plugin do.
    /// </summary>
    public Task<PluginContentReport> InstallAsync(
        string achievements,
        CancellationToken ct,
        string version = "1.0.0",
        bool overwrite = false
    )
    {
        Write(achievements);

        return _content.InstallAsync(
            PLUGIN,
            Pack,
            version,
            new PluginContentOptions(STAFF, overwrite),
            ct
        );
    }

    /// <summary>What <see cref="InstallAsync"/> would do, with nothing written.</summary>
    public Task<PluginContentReport> PlanAsync(string achievements, CancellationToken ct)
    {
        Write(achievements);

        return _content.PlanAsync(PLUGIN, Pack, "1.0.0", new PluginContentOptions(STAFF), ct);
    }

    /// <summary>The latest revision of every definition the hotel has, by id.</summary>
    public async Task<ImmutableArray<AchievementDefinition>> StoredAsync(CancellationToken ct) =>
        [.. (await Catalog.StoredAsync(ct)).OrderBy(x => x.Id)];

    private void Write(string achievements)
    {
        var content = Path.Combine(Pack, PluginContent.FOLDER);

        Directory.CreateDirectory(content);
        File.WriteAllText(Path.Combine(content, "achievements.json"), achievements);
    }
}
