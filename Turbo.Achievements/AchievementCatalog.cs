using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Turbo.Achievements.Configuration;
using Turbo.Database.Context;
using Turbo.Primitives.Achievements;
using Turbo.Primitives.Achievements.Enums;
using Turbo.Primitives.Packs;
using Turbo.Primitives.Players.Providers;
using Turbo.Primitives.Players.Wallet;
using Turbo.Primitives.Texts;

namespace Turbo.Achievements;

/// <summary>Validated immutable revisions. A failed reload never replaces the published catalog.</summary>
public sealed class AchievementCatalog : IAchievementCatalog
{
    private readonly IDbContextFactory<TurboDbContext> _database;
    private readonly ICurrencyTypeProvider _currencies;
    private readonly AchievementConfig _config;
    private readonly IHotelTextProvider _texts;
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
        AchievementBadgeAssets? badgeAssets = null
    )
    {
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

    public async Task ReloadAsync(CancellationToken ct)
    {
        await _publication.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var next = await StoredAsync(ct).ConfigureAwait(false);
            Validate(next, [], HotelTexts.Empty);
            lock (_gate)
                _current = next;
        }
        finally
        {
            _publication.Release();
        }
    }

    /// <summary>
    /// The latest revision of every definition the hotel has stored, in the catalog's order:
    /// what <see cref="ReloadAsync"/> publishes, read without publishing it.
    /// </summary>
    public async Task<ImmutableArray<AchievementDefinition>> StoredAsync(CancellationToken ct)
    {
        var db = await _database.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbScope = db.ConfigureAwait(false);
        var rows = await db
            .AchievementDefinitions.AsNoTracking()
            .ToListAsync(ct)
            .ConfigureAwait(false);

        return
        [
            .. rows.GroupBy(x => x.AchievementId)
                .Select(x => x.MaxBy(r => r.Revision)!)
                .Select(x => AchievementDefinitionJson.Read(x.DefinitionJson))
                .OrderBy(x => x.Order)
                .ThenBy(x => x.Id),
        ];
    }

    /// <summary>
    /// What each of these names that the hotel lacks, by its key: the source it counts (one a
    /// plugin registers, when that plugin is not loaded), the currency a wallet reward pays in,
    /// and for an enabled one the badge image and the name text of each level (a missing
    /// description only shows blank).
    /// <see cref="ImportAsync"/> refuses a definition for any of them. One that lacks nothing is
    /// left out.
    /// </summary>
    public async Task<ImmutableDictionary<string, ImmutableArray<string>>> LackingAsync(
        ImmutableArray<AchievementDefinition> definitions,
        CancellationToken ct
    )
    {
        var enabled = definitions.Where(x => x.State == AchievementState.Enabled).ToArray();

        await _badgeAssets
            .CheckAsync(enabled.SelectMany(x => x.Levels).Select(x => x.BadgeCode), ct)
            .ConfigureAwait(false);

        var texts = await _texts.GetTextsAsync(BadgeNameKeys(enabled), ct).ConfigureAwait(false);
        var lacking = ImmutableDictionary.CreateBuilder<string, ImmutableArray<string>>(
            StringComparer.Ordinal
        );

        foreach (var definition in definitions)
        {
            var names = new List<string>();

            lock (_gate)
                if (!_sources.ContainsKey((definition.Source, definition.SourceVersion)))
                    names.Add(
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"source {definition.Source} (version {definition.SourceVersion})"
                        )
                    );

            foreach (
                var kind in definition
                    .Levels.SelectMany(x => x.Rewards)
                    .Where(x => x.Handler == AchievementReward.WALLET)
                    .Select(x => x.Currency)
                    .OfType<CurrencyKind>()
                    .Distinct()
            )
                if (!_currencies.TryGetCurrencyTypeId(kind, out _))
                    names.Add(ContentNames.Currency(CurrencyKeys.KeyOf(kind)));

            if (definition.State == AchievementState.Enabled)
                foreach (var level in definition.Levels)
                {
                    if (!_badgeAssets.Exists(level.BadgeCode))
                        names.Add($"badge image {_badgeAssets.Describe(level.BadgeCode)}");

                    if (!HasBadgeName(texts, level.BadgeCode))
                        names.Add(
                            ContentNames.Text(
                                AchievementBadgeCodes.NAME_KEY
                                    + AchievementBadgeCodes.BaseOf(level.BadgeCode)
                            )
                        );
                }

            if (names.Count > 0)
                lacking[definition.Key] = [.. names.Distinct(StringComparer.Ordinal)];
        }

        return lacking.ToImmutable();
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
                    definitions
                        .Where(x => x.State == AchievementState.Enabled)
                        .SelectMany(x => x.Levels)
                        .Select(x => x.BadgeCode),
                    ct
                )
                .ConfigureAwait(false);
            var badgeTexts = await _texts
                .GetTextsAsync(BadgeNameKeys(definitions), ct)
                .ConfigureAwait(false);
            Validate(combined, [.. definitions.Select(x => x.Id)], badgeTexts);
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

    /// <summary>
    /// Throws for a catalog that is not sound. What the hotel has to have for an achievement (its
    /// source, currencies, badge images and names) is asked only of the ones in
    /// <paramref name="publishing"/>: one the hotel holds already may lack them, as Habbo's do on a
    /// new hotel until its texts and badge images are in, and that stops no other from being
    /// published, retired or turned off.
    /// </summary>
    private void Validate(
        ImmutableArray<AchievementDefinition> definitions,
        ImmutableHashSet<int> publishing,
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
                var isPublished = publishing.Contains(d.Id);

                if (
                    d.Id < 1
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
                    if (isPublished)
                        throw new InvalidOperationException("Unknown achievement source/version.");
                }
                else if (!source.Allows(d.Reducer))
                    throw new InvalidOperationException("Source reducer mismatch.");
                if (
                    isPublished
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
                    if (isPublished && d.State == AchievementState.Enabled)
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
                                reward.Handler == AchievementReward.WALLET
                                && (
                                    reward.Version != 1
                                    || reward.Currency is not { } kind
                                    || reward.Amount <= 0
                                    || (
                                        isPublished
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

    /// <summary>The name texts an enabled achievement's badges are checked against, to read at once.</summary>
    private static IEnumerable<string> BadgeNameKeys(
        IEnumerable<AchievementDefinition> definitions
    ) =>
        definitions
            .Where(x => x.State == AchievementState.Enabled)
            .SelectMany(x => x.Levels)
            .SelectMany(x => new[] { x.BadgeCode, AchievementBadgeCodes.BaseOf(x.BadgeCode) })
            .Select(x => AchievementBadgeCodes.NAME_KEY + x);

    private static bool HasBadgeName(HotelTexts texts, string code) =>
        // The client resolves a badge's exact text first, then its base text with level tokens.
        texts.TryGetText(AchievementBadgeCodes.NAME_KEY + code, out _)
        || texts.TryGetText(
            AchievementBadgeCodes.NAME_KEY + AchievementBadgeCodes.BaseOf(code),
            out _
        );

    /// <summary>The longest value a fact may carry (<c>AchievementFactRecorder</c>), so a longer match could never fire.</summary>
    private const int MAX_FACT_VALUE_LENGTH = 512;

    private static bool ValidKey(string key) => Regex.IsMatch(key, "^[a-z][a-z0-9_.-]{0,63}$");
}
