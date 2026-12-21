using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Turbo.Achievements.Configuration;
using Turbo.Database.Context;
using Turbo.Primitives.Achievements;
using Turbo.Primitives.Achievements.Enums;
using Turbo.Primitives.Players.Providers;
using Turbo.Primitives.Texts;

namespace Turbo.Achievements;

/// <summary>Validated immutable revisions. A failed reload never replaces the published catalog.</summary>
public sealed class AchievementCatalog : IAchievementCatalog
{
    private readonly IDbContextFactory<TurboDbContext> _database;
    private readonly ICurrencyTypeProvider _currencies;
    private readonly AchievementConfig _config;
    private readonly IHotelTextProvider _texts;
    private readonly ILogger<AchievementCatalog>? _logger;
    private readonly IAchievementPackRegistry? _packs;
    private readonly AchievementBadgeAssets _badgeAssets;
    private readonly object _gate = new();
    private readonly SemaphoreSlim _publication = new(1, 1);
    private readonly Dictionary<(string, int), AchievementSourceDefinition> _sources = [];
    private ImmutableArray<AchievementDefinition> _current = [];
    public string DefaultCategory => _config.DefaultCategory;

    public AchievementCatalog(
        IDbContextFactory<TurboDbContext> database,
        ICurrencyTypeProvider currencies,
        IOptions<AchievementConfig> config,
        IHotelTextProvider texts,
        ILogger<AchievementCatalog>? logger = null,
        IAchievementPackRegistry? packs = null,
        AchievementBadgeAssets? badgeAssets = null
    )
    {
        _logger = logger;
        _packs = packs;
        _badgeAssets = badgeAssets ?? new AchievementBadgeAssets(config);
        _database = database;
        _currencies = currencies;
        _config = config.Value;
        _texts = texts;
        foreach (var source in CoreAchievementSources.All)
            _sources.Add((source.Key, source.Version), source);
    }

    public ImmutableArray<AchievementDefinition> Current
    {
        get
        {
            lock (_gate)
                return _current;
        }
    }

    public IDisposable RegisterSources(IEnumerable<AchievementSourceDefinition> sources)
    {
        var batch = sources.ToArray();
        lock (_gate)
        {
            if (
                batch.Length == 0
                || batch.Select(x => (x.Key, x.Version)).Distinct().Count() != batch.Length
                || batch.Any(x =>
                    !ValidKey(x.Key)
                    || x.Version <= 0
                    || !Enum.IsDefined(x.Reducer)
                    || (
                        !x.AlsoReducers.IsDefaultOrEmpty
                        && x.AlsoReducers.Any(r => !Enum.IsDefined(r))
                    )
                    || _sources.ContainsKey((x.Key, x.Version))
                )
            )
                throw new ArgumentException(
                    "Invalid or colliding achievement sources.",
                    nameof(sources)
                );
            foreach (var source in batch)
                _sources.Add((source.Key, source.Version), source);
        }
        return new AchievementRegistration(() =>
        {
            lock (_gate)
                foreach (var source in batch)
                    _sources.Remove((source.Key, source.Version));
        });
    }

    /// <summary>
    /// Installs every registered pack. A pack only adds: a definition whose key or id the hotel
    /// already has is left exactly as it is, so hotel edits and retirements survive a new pack
    /// version while its new achievements still arrive. Each pack goes through the same audited,
    /// validated import an administrator would run, and one failing (for example no badge asset
    /// directory or texts yet) never stops another or startup.
    /// </summary>
    private async Task InstallPacksAsync(CancellationToken ct)
    {
        if (_packs is null)
            return;
        foreach (var pack in _packs.Packs.OrderBy(x => x.Key, StringComparer.Ordinal))
        {
            try
            {
                await InstallPackAsync(pack, ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(
                    ex,
                    "The achievement pack {Pack} was not installed. Fix what the error names (badge asset directory, badge texts), then run: achievement reload",
                    pack.Key
                );
            }
        }
    }

    private async Task InstallPackAsync(IAchievementPack pack, CancellationToken ct)
    {
        var db = await _database.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbScope = db.ConfigureAwait(false);
        var stored = (
            await db.AchievementDefinitions.AsNoTracking().ToListAsync(ct).ConfigureAwait(false)
        )
            .Select(x => AchievementDefinitionJson.Read(x.DefinitionJson))
            .ToList();
        var keys = stored.Select(x => x.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var ids = stored.Select(x => x.Id).ToHashSet();
        var definitions = Payable(pack);
        var missing = definitions
            .Where(x => !keys.Contains(x.Key) && !ids.Contains(x.Id))
            .ToImmutableArray();
        foreach (var clash in definitions.Where(x => !keys.Contains(x.Key) && ids.Contains(x.Id)))
            _logger?.LogWarning(
                "Pack {Pack} was not given achievement {Key}: id {Id} is already used by another achievement",
                pack.Key,
                clash.Key,
                clash.Id
            );
        if (!missing.IsEmpty)
        {
            // The same pack version can have different definitions still missing from one start to
            // the next, and an operation id must always mean the same request, so it names what it adds.
            await ImportAsync(
                    missing,
                    apply: true,
                    actor: "turbo",
                    reason: $"Install the {pack.Key} achievement pack",
                    operationId: $"pack:{pack.Key}:{pack.Version}:{Fingerprint(missing)}",
                    ct
                )
                .ConfigureAwait(false);
            _logger?.LogInformation(
                "Installed {Count} achievements from the {Pack} pack.",
                missing.Length,
                pack.Key
            );
        }

        await HookInstalledAsync(pack, definitions, stored, ct).ConfigureAwait(false);
        await RewardInstalledAsync(pack, definitions, stored, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// The pack's definitions without the level rewards in a currency the hotel has no
    /// <c>currency_types</c> row for (a hotel whose duckets are not activity point type 0), which
    /// would refuse the whole pack. Logged, so the hotel can add the currency; the next start
    /// then gives the rewards to the achievements still as the pack installed them.
    /// </summary>
    private ImmutableArray<AchievementDefinition> Payable(IAchievementPack pack)
    {
        var dropped = 0;
        var definitions = pack
            .Definitions.Select(definition =>
                definition with
                {
                    Levels =
                    [
                        .. definition.Levels.Select(level =>
                        {
                            var payable = level
                                .Rewards.Where(x =>
                                    x.Handler != "wallet"
                                    || x.Currency is not { } kind
                                    || _currencies.TryGetCurrencyTypeId(kind, out _)
                                )
                                .ToImmutableArray();
                            dropped += level.Rewards.Length - payable.Length;

                            return payable.Length == level.Rewards.Length
                                ? level
                                : level with
                                {
                                    Rewards = payable,
                                };
                        }),
                    ],
                }
            )
            .ToImmutableArray();

        if (dropped > 0)
            _logger?.LogWarning(
                "{Count} level rewards of the {Pack} achievement pack are in a currency this hotel has no currency_types row for, so those levels pay nothing. Add the currency, then restart.",
                dropped,
                pack.Key
            );

        return definitions;
    }

    /// <summary>
    /// Gives achievements a pack installed without level rewards the rewards a later version of
    /// the pack has for them (the Habbo pack's recorded duckets). As with
    /// <see cref="HookInstalledAsync"/>, only a row the hotel never touched changes: its latest
    /// revision pays nothing at any level and is otherwise the pack's definition. A row on the
    /// placeholder source is left for the hook, which moves it with the pack's rewards. Each
    /// achievement is its own import (<see cref="ImportEachAsync"/>), so a refusal is logged and
    /// holds back only the achievement it names.
    /// </summary>
    private async Task RewardInstalledAsync(
        IAchievementPack pack,
        ImmutableArray<AchievementDefinition> definitions,
        List<AchievementDefinition> stored,
        CancellationToken ct
    )
    {
        var latest = stored
            .GroupBy(x => x.Id)
            .Select(x => x.MaxBy(d => d.Revision)!)
            .ToDictionary(x => x.Id);
        var rewarded = definitions
            .Where(x =>
                x.Source != AchievementSources.UNHOOKED
                && x.Levels.Any(level => !level.Rewards.IsEmpty)
                && latest.TryGetValue(x.Id, out var current)
                && current.Levels.All(level => level.Rewards.IsEmpty)
                && SameApartFromRevision(current, WithoutRewards(x))
            )
            .Select(x => x with { Revision = latest[x.Id].Revision + 1 })
            .ToImmutableArray();

        var (given, refused) = await ImportEachAsync(
                pack,
                rewarded,
                "pack-rewards",
                key =>
                    $"Give achievement {key} of the {pack.Key} achievement pack its level rewards",
                ct
            )
            .ConfigureAwait(false);
        foreach (var (key, error) in refused)
            _logger?.LogWarning(
                error,
                "Achievement {Key} of the {Pack} pack was not given its level rewards; it pays nothing. Fix what the error names, then run: achievement reload",
                key,
                pack.Key
            );
        if (given > 0)
            _logger?.LogInformation(
                "Gave {Count} achievements of the {Pack} pack their level rewards.",
                given,
                pack.Key
            );
    }

    private static AchievementDefinition WithoutRewards(AchievementDefinition definition) =>
        definition with
        {
            Levels = [.. definition.Levels.Select(x => x with { Rewards = [] })],
        };

    /// <summary>Compared as JSON, because the level lists are immutable arrays whose record equality compares references.</summary>
    private static bool SameApartFromRevision(AchievementDefinition a, AchievementDefinition b) =>
        JsonSerializer.Serialize(a with { Revision = 0 })
        == JsonSerializer.Serialize(b with { Revision = 0 });

    /// <summary>
    /// Moves achievements a pack installed on the placeholder source onto the real source a later
    /// version of the pack records them on (the crackables records, once crackable furni record
    /// their hits). Only a row the hotel never touched moves: the pack's own first revision, still
    /// on <see cref="AchievementSources.UNHOOKED"/>, where no progress can exist. A row the hotel
    /// edited is the hotel's and stays as it is. Each achievement is its own import
    /// (<see cref="ImportEachAsync"/>), so a refusal (a badge image the hotel lacks) is logged
    /// and leaves only the achievement it names on the placeholder.
    /// </summary>
    private async Task HookInstalledAsync(
        IAchievementPack pack,
        ImmutableArray<AchievementDefinition> definitions,
        List<AchievementDefinition> stored,
        CancellationToken ct
    )
    {
        var latest = stored
            .GroupBy(x => x.Id)
            .Select(x => x.MaxBy(d => d.Revision)!)
            .ToDictionary(x => x.Id);
        var hooked = definitions
            .Where(x =>
                x.Source != AchievementSources.UNHOOKED
                && latest.TryGetValue(x.Id, out var current)
                && string.Equals(current.Key, x.Key, StringComparison.OrdinalIgnoreCase)
                && current.Source == AchievementSources.UNHOOKED
                && current.Revision == 1
            )
            .Select(x => x with { Revision = 2 })
            .ToImmutableArray();

        var (moved, refused) = await ImportEachAsync(
                pack,
                hooked,
                "pack-hook",
                key => $"Hook achievement {key} of the {pack.Key} achievement pack",
                ct
            )
            .ConfigureAwait(false);
        foreach (var (key, error) in refused)
            _logger?.LogWarning(
                error,
                "Achievement {Key} of the {Pack} pack was not hooked to its source; it stays on the placeholder. Fix what the error names, then run: achievement reload",
                key,
                pack.Key
            );
        if (moved > 0)
            _logger?.LogInformation(
                "Hooked {Count} achievements of the {Pack} pack to their sources.",
                moved,
                pack.Key
            );
    }

    /// <summary>
    /// Imports a pack's changes to rows it installed one achievement at a time, each its own
    /// audited import, so one the hotel cannot take yet (a badge image or name it lacks) stays as
    /// it is without holding back the rest. Returns how many went in and what refused each other
    /// one, for the caller to log; the next start or <c>achievement reload</c> tries those again.
    /// </summary>
    private async Task<(int Imported, List<(string Key, Exception Error)> Refused)> ImportEachAsync(
        IAchievementPack pack,
        ImmutableArray<AchievementDefinition> definitions,
        string operation,
        Func<string, string> reason,
        CancellationToken ct
    )
    {
        var imported = 0;
        var refused = new List<(string Key, Exception Error)>();
        foreach (var definition in definitions)
        {
            try
            {
                await ImportAsync(
                        [definition],
                        apply: true,
                        actor: "turbo",
                        reason: reason(definition.Key),
                        operationId: $"{operation}:{pack.Key}:{pack.Version}:{Fingerprint([definition])}",
                        ct
                    )
                    .ConfigureAwait(false);
                imported++;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                refused.Add((definition.Key, ex));
            }
        }

        return (imported, refused);
    }

    private static string Fingerprint(ImmutableArray<AchievementDefinition> definitions) =>
        Convert.ToHexString(
            SHA256.HashData(
                Encoding.UTF8.GetBytes(string.Join(',', definitions.Select(x => x.Key)))
            )
        )[..8];

    public async Task ReloadAsync(CancellationToken ct)
    {
        await InstallPacksAsync(ct).ConfigureAwait(false);
        await _publication.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var db = await _database.CreateDbContextAsync(ct).ConfigureAwait(false);
            await using var dbScope = db.ConfigureAwait(false);
            var rows = await db
                .AchievementDefinitions.AsNoTracking()
                .ToListAsync(ct)
                .ConfigureAwait(false);
            var next = rows.GroupBy(x => x.AchievementId)
                .Select(x => x.MaxBy(r => r.Revision)!)
                .Select(x => AchievementDefinitionJson.Read(x.DefinitionJson))
                .OrderBy(x => x.Order)
                .ThenBy(x => x.Id)
                .ToImmutableArray();
            Validate(next, allowRetainedSources: true, HotelTexts.Empty);
            lock (_gate)
                _current = next;
        }
        finally
        {
            _publication.Release();
        }
    }

    public async Task ImportAsync(
        ImmutableArray<AchievementDefinition> definitions,
        bool apply,
        string actor,
        string reason,
        string operationId,
        CancellationToken ct
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(actor);
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        ArgumentException.ThrowIfNullOrWhiteSpace(operationId);
        if (operationId.Length > 160)
            throw new ArgumentException(
                "Operation id exceeds 160 characters.",
                nameof(operationId)
            );
        await _publication.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var db = await _database.CreateDbContextAsync(ct).ConfigureAwait(false);
            await using var dbScope = db.ConfigureAwait(false);
            var request = JsonSerializer.Serialize(definitions);
            var receipt = await db
                .AchievementAudit.SingleOrDefaultAsync(x => x.OperationId == operationId, ct)
                .ConfigureAwait(false);
            if (receipt is not null)
            {
                if (
                    receipt.Actor != actor
                    || receipt.Reason != reason
                    || receipt.RequestJson != request
                )
                    throw new InvalidOperationException("Audit operation id collision.");
                return;
            }
            var rows = await db
                .AchievementDefinitions.AsNoTracking()
                .ToListAsync(ct)
                .ConfigureAwait(false);
            var existing = rows.Select(x => AchievementDefinitionJson.Read(x.DefinitionJson))
                .ToArray();
            var combined = existing
                .GroupBy(x => x.Id)
                .Select(x => x.MaxBy(d => d.Revision)!)
                .Where(x => !definitions.Any(d => d.Id == x.Id))
                .Concat(definitions)
                .OrderBy(x => x.Order)
                .ThenBy(x => x.Id)
                .ToImmutableArray();
            await _badgeAssets
                .CheckAsync(
                    combined
                        .Where(x => x.State == AchievementState.Enabled)
                        .SelectMany(x => x.Levels)
                        .Select(x => x.BadgeCode),
                    ct
                )
                .ConfigureAwait(false);
            var badgeTexts = await _texts
                .GetTextsAsync(BadgeNameKeys(combined), ct)
                .ConfigureAwait(false);
            Validate(combined, allowRetainedSources: false, badgeTexts);
            foreach (var definition in definitions)
            {
                var history = existing.Where(x => x.Id == definition.Id).ToArray();
                if (
                    history.Any(x =>
                        x.Key != definition.Key
                        // Nothing records the placeholder source, so no progress can exist yet and
                        // the definition may be moved to a real source and reducer once.
                        || (
                            x.Source != AchievementSources.UNHOOKED
                            && (
                                x.Source != definition.Source
                                || x.SourceVersion != definition.SourceVersion
                                || x.Reducer != definition.Reducer
                            )
                        )
                        || x.Levels.Length > definition.Levels.Length
                    )
                )
                    throw new InvalidOperationException(
                        "An existing achievement identity, source, reducer or level count cannot be reinterpreted."
                    );
                var sameRevision = history.FirstOrDefault(x => x.Revision == definition.Revision);
                if (
                    sameRevision is not null
                    && JsonSerializer.Serialize(sameRevision)
                        != JsonSerializer.Serialize(definition)
                )
                    throw new InvalidOperationException(
                        "Published definition revisions are immutable."
                    );
                if (history.Length > 0 && definition.Revision < history.Max(x => x.Revision))
                    throw new InvalidOperationException("Cannot publish an older revision.");
            }
            if (!apply)
                return;
            foreach (var definition in definitions)
                if (!existing.Any(x => x.Id == definition.Id && x.Revision == definition.Revision))
                    db.AchievementDefinitions.Add(
                        new()
                        {
                            AchievementId = definition.Id,
                            Revision = definition.Revision,
                            DefinitionJson = JsonSerializer.Serialize(definition),
                        }
                    );
            db.AchievementAudit.Add(
                new()
                {
                    OperationId = operationId,
                    Actor = actor,
                    Reason = reason,
                    RequestJson = request,
                    OccurredAtUtc = DateTime.UtcNow,
                    BeforeJson = JsonSerializer.Serialize(existing),
                    AfterJson = JsonSerializer.Serialize(combined),
                }
            );
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            lock (_gate)
                _current = combined;
        }
        finally
        {
            _publication.Release();
        }
    }

    private void Validate(
        ImmutableArray<AchievementDefinition> definitions,
        bool allowRetainedSources,
        HotelTexts texts
    )
    {
        if (
            definitions.IsDefault
            || definitions.Length > _config.MaxDefinitions
            || definitions.Select(x => x.Id).Distinct().Count() != definitions.Length
            || definitions.Select(x => x.Key).Distinct(StringComparer.OrdinalIgnoreCase).Count()
                != definitions.Length
        )
            throw new InvalidOperationException("Invalid definition batch or colliding ids/keys.");
        var badgeCodes = definitions.SelectMany(x => x.Levels).Select(x => x.BadgeCode).ToArray();
        if (badgeCodes.Distinct(StringComparer.OrdinalIgnoreCase).Count() != badgeCodes.Length)
            throw new InvalidOperationException(
                "Achievement badge codes cannot collide across the catalog."
            );
        lock (_gate)
            foreach (var d in definitions)
            {
                if (
                    d.Id < 1
                    || (!allowRetainedSources && !IdAllowed(d.Id))
                    || !ValidKey(d.Key)
                    || !ValidKey(d.Category)
                    || d.Revision <= 0
                    || d.SourceVersion <= 0
                    || d.UnitDivisor <= 0
                    || d.Levels.IsDefaultOrEmpty
                    || d.Levels.Length > 100
                    || d.DisplayMethod is < 0 or > 2
                    || !Enum.IsDefined(d.State)
                    || d.State == AchievementState.WiredControlled
                )
                    throw new InvalidOperationException(
                        "Invalid achievement identity, units or packet limits."
                    );
                if (
                    d.ActiveFromUtc is { Kind: not DateTimeKind.Utc }
                    || d.ActiveUntilUtc is { Kind: not DateTimeKind.Utc }
                    || (
                        d.ActiveFromUtc is { } activeFrom
                        && d.ActiveUntilUtc is { } activeUntil
                        && activeFrom >= activeUntil
                    )
                )
                    throw new InvalidOperationException(
                        "An active window needs UTC times with the start before the end."
                    );
                if (!_sources.TryGetValue((d.Source, d.SourceVersion), out var source))
                {
                    if (!allowRetainedSources)
                        throw new InvalidOperationException("Unknown achievement source/version.");
                }
                else if (!source.Allows(d.Reducer))
                    throw new InvalidOperationException("Source reducer mismatch.");
                if (
                    !allowRetainedSources
                    && d.State == AchievementState.Enabled
                    && d.Source == AchievementSources.UNHOOKED
                )
                    throw new InvalidOperationException(
                        $"Achievement {d.Key} cannot be enabled: nothing records facts for it yet. Move it to a source something records first."
                    );
                if (
                    d.Match is { } narrowing
                    && (
                        !Enum.IsDefined(narrowing.ValueFrom)
                        || narrowing.Values.IsDefault
                        || narrowing.Values.Length > _config.MaxMatchValues
                        || narrowing.Values.Any(x =>
                            string.IsNullOrEmpty(x) || x.Length > MAX_FACT_VALUE_LENGTH
                        )
                        || (
                            narrowing.ValueFrom == AchievementValueSource.UtcDate
                            && (
                                d.Reducer != AchievementReducer.Distinct
                                || narrowing.Values.Length > 0
                            )
                        )
                    )
                )
                    throw new InvalidOperationException(
                        "Invalid match: a UTC-date value needs the distinct reducer and no value list, and values must be 1-512 characters."
                    );
                var previous = d.Reducer == AchievementReducer.Rank ? int.MaxValue : -1;
                if (d.Levels.Sum(x => (long)x.Score) > int.MaxValue)
                    throw new InvalidOperationException("Achievement score exceeds packet limits.");
                // A level's code is its own: the family a badge replaces within is the
                // achievement's list of codes (unique across the catalog), not a shared prefix,
                // so Habbo's ACH_Profile1 and ACH_Profile2 are each one level of their own and
                // ACH_bazaar171 .. ACH_bazaar1710 are bazaar17's ten.
                foreach (var level in d.Levels)
                {
                    if (
                        level.Requirement < 0
                        || (d.Reducer == AchievementReducer.Rank && level.Requirement == 0)
                        || level.Score < 0
                        || !Regex.IsMatch(level.BadgeCode, "^ACH_[A-Za-z0-9_]{1,60}$")
                        || (
                            d.Reducer == AchievementReducer.Rank
                                ? level.Requirement >= previous
                                : level.Requirement <= previous
                        )
                    )
                        throw new InvalidOperationException(
                            "Invalid badge, score or cumulative requirements."
                        );
                    previous = level.Requirement;
                    if (!allowRetainedSources && d.State == AchievementState.Enabled)
                    {
                        if (!_badgeAssets.Exists(level.BadgeCode))
                            throw new InvalidOperationException(
                                $"Enabled achievement {d.Key} requires the badge image {_badgeAssets.Describe(level.BadgeCode)}."
                            );
                        // Only the name: Habbo gives every badge one, but not every badge a
                        // description (bazaar17's ten levels have none), and the client shows a
                        // missing description as a blank line (HabboLocalizationManager.getBadgeDesc).
                        if (!HasBadgeName(texts, level.BadgeCode))
                            throw new InvalidOperationException(
                                $"Enabled achievement {d.Key} requires a localized badge name for {level.BadgeCode}."
                            );
                    }
                    foreach (var reward in level.Rewards)
                        if (
                            !ValidKey(reward.Handler)
                            || reward.Version <= 0
                            || reward.Amount < 0
                            || reward.Payload.Length > 65535
                            || (
                                reward.Handler == "wallet"
                                && (
                                    reward.Version != 1
                                    || reward.Currency is not { } kind
                                    || reward.Amount <= 0
                                    || (
                                        !allowRetainedSources
                                        && !_currencies.TryGetCurrencyTypeId(kind, out _)
                                    )
                                )
                            )
                        )
                            throw new InvalidOperationException(
                                "Invalid reward payload or currency."
                            );
                }
            }
    }

    private const string BADGE_NAME = "badge_name_";

    /// <summary>The name texts an enabled achievement's badges are checked against, to read at once.</summary>
    private static IEnumerable<string> BadgeNameKeys(
        IEnumerable<AchievementDefinition> definitions
    ) =>
        definitions
            .Where(x => x.State == AchievementState.Enabled)
            .SelectMany(x => x.Levels)
            .SelectMany(x => new[] { x.BadgeCode, BadgeBase(x.BadgeCode) })
            .Select(x => BADGE_NAME + x);

    private static bool HasBadgeName(HotelTexts texts, string code) =>
        // The client resolves a badge's exact text first, then its base text with level tokens.
        texts.TryGetText(BADGE_NAME + code, out _)
        || texts.TryGetText(BADGE_NAME + BadgeBase(code), out _);

    private static string BadgeBase(string code) => Regex.Replace(code, "[0-9]+$", "");

    /// <summary>The longest value a fact may carry (<c>AchievementFactRecorder</c>), so a longer match could never fire.</summary>
    private const int MAX_FACT_VALUE_LENGTH = 512;

    /// <summary>
    /// A hotel's own achievements start at <see cref="AchievementIds.CUSTOM_START"/>; below it an id
    /// belongs to a registered pack. Rows already stored are not checked, so a plugin's pack that
    /// is no longer installed never stops the hotel from starting.
    /// </summary>
    private bool IdAllowed(int id) =>
        id >= AchievementIds.CUSTOM_START
        || (_packs?.Packs.Any(p => p.IdRanges.Any(r => r.Contains(id))) ?? false);

    private static bool ValidKey(string key) => Regex.IsMatch(key, "^[a-z][a-z0-9_.-]{0,63}$");
}
