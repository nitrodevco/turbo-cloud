using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Achievements;
using Turbo.Primitives.Achievements.Enums;
using Turbo.Primitives.Gamedata;
using Turbo.Primitives.Players.Permissions;
using Turbo.Primitives.Players.Wallet;
using Turbo.Primitives.Plugins.Content;

namespace Turbo.Achievements.Content;

/// <summary>
/// The hotel's achievements as plugin content (<c>content/achievements.json</c>), by key, each
/// the latest revision of its definition. An item names no id and no revision: a new one takes
/// the next id the hotel has free, and a change is published as the next revision, through the
/// catalog's own audited import (<see cref="AchievementCatalog.ImportAsync"/>), so it is checked
/// as a definition staff publish in the panel is. One that names a currency the hotel has not,
/// or is enabled without its badge images and texts, waits for them
/// (<see cref="AchievementCatalog.LackingAsync"/>). Nothing a player earned is ever taken back,
/// so an achievement taken back with its plugin is archived, and one staff hid stays hidden.
/// </summary>
internal sealed class AchievementContentSection(AchievementCatalog catalog)
    : JsonContentSection<AchievementContentItem>
{
    private const string GONE = "The achievement it was is gone.";

    /// <summary>A check is never recorded, so every one can share an operation id.</summary>
    private const string CHECK_OPERATION = "content-check";
    private const string CHECK_REASON = "Check a plugin's content";

    /// <summary>The id of a definition the hotel has yet to number.</summary>
    private const int UNNUMBERED = 0;
    private const int FIRST_REVISION = 1;
    private const int DEFAULT_SCORE = 10;
    private const string NO_PAYLOAD = "{}";

    public override string Name => "achievements";

    public override string Title => "Achievements";

    /// <summary>After the currencies its rewards pay in.</summary>
    public override int Order => 70;

    public override string InstallNode => PermissionNodes.Content.MANAGE;

    public override string ExportNode => PermissionNodes.Admin.CONTENT_VIEW;

    protected override string KeyOf(AchievementContentItem item) => item.Key!;

    protected override AchievementContentItem Normalize(AchievementContentItem item)
    {
        var key = (item.Key ?? string.Empty).Trim().ToLowerInvariant();

        if (key.Length == 0)
            throw new ArgumentException("It has no key.");

        if (item.Reducer is null)
            throw new ArgumentException("It has no reducer.");

        // Whole as the hotel's own row reads: the defaults are the definition's.
        return ItemOf(DefinitionOf(item with { Key = key }, UNNUMBERED, FIRST_REVISION));
    }

    public override async Task<ImmutableArray<ContentRow>> ReadAsync(
        ContentLookup? lookup,
        CancellationToken ct
    )
    {
        var keys = lookup?.Keys.ToHashSet(StringComparer.Ordinal);
        var ids = lookup?.TargetIds.Select(IdOf).OfType<int>().ToHashSet();

        return
        [
            .. (await catalog.StoredAsync(ct).ConfigureAwait(false))
                .Where(x => lookup is null || keys!.Contains(x.Key) || ids!.Contains(x.Id))
                .Select(x => RowOf(x)),
        ];
    }

    public override Task<ImmutableDictionary<string, ImmutableArray<string>>> MissingAsync(
        ImmutableArray<ContentItem> items,
        PluginContentOptions options,
        CancellationToken ct
    ) =>
        catalog.LackingAsync(
            [.. items.Select(x => DefinitionOf(ItemOf(x.Value), UNNUMBERED, FIRST_REVISION))],
            ct
        );

    public override async Task<ImmutableArray<ContentWritten>> WriteAsync(
        ContentBatch batch,
        CancellationToken ct
    )
    {
        var stored = await StoredByIdAsync(ct).ConfigureAwait(false);
        var drafts = new List<(string Key, AchievementDefinition Draft)>(batch.Items.Length);
        var gone = new HashSet<string>(StringComparer.Ordinal);

        foreach (var write in batch.Items)
        {
            var item = ItemOf(write.Value);

            if (write.TargetId is null)
                drafts.Add((write.Key, DefinitionOf(item, UNNUMBERED, FIRST_REVISION)));
            else if (IdOf(write.TargetId) is { } id && stored.TryGetValue(id, out var latest))
                drafts.Add((write.Key, DefinitionOf(item, id, latest.Revision + 1)));
            else
                gone.Add(write.Key);
        }

        var published = await PublishAsync(
                drafts,
                stored,
                batch.Actor,
                $"Content of the plugin {batch.Actor.PluginKey}, installed by {By(batch.Actor)}",
                batch.DryRun,
                ct
            )
            .ConfigureAwait(false);

        return
        [
            .. batch.Items.Select(x =>
                gone.Contains(x.Key) ? ContentWritten.Refused(x.Key, GONE) : published[x.Key]
            ),
        ];
    }

    public override async Task<ImmutableArray<ContentWritten>> RemoveAsync(
        ImmutableArray<ContentRow> rows,
        ContentActor actor,
        bool dryRun,
        CancellationToken ct
    )
    {
        var stored = await StoredByIdAsync(ct).ConfigureAwait(false);

        var drafts = new List<(string Key, AchievementDefinition Draft)>(rows.Length);

        // One nobody is shown, or that awards nothing any more, is as taken back as it gets.
        foreach (var row in rows)
            if (
                IdOf(row.TargetId) is { } id
                && stored.TryGetValue(id, out var latest)
                && latest.State is not (AchievementState.Archived or AchievementState.Disabled)
            )
                drafts.Add(
                    (
                        row.Key,
                        latest with
                        {
                            Revision = latest.Revision + 1,
                            State = AchievementState.Archived,
                        }
                    )
                );

        var published = await PublishAsync(
                drafts,
                stored,
                actor,
                $"Archived with the data of the plugin {actor.PluginKey}, by {By(actor)}",
                dryRun,
                ct
            )
            .ConfigureAwait(false);

        return
        [
            .. rows.Select(row =>
                published.GetValueOrDefault(row.Key) ?? ContentWritten.Done(row.Key, row.TargetId)
            ),
        ];
    }

    /// <summary>One of the hotel's definitions as a pack would hold it.</summary>
    internal ContentRow RowOf(AchievementDefinition definition) =>
        RowOf(ItemOf(definition), definition.Id);

    /// <summary>
    /// Publishes the drafts the catalog takes as one audited batch, and answers each by its key:
    /// the definition it is now, or why the catalog refused it. A draft without an id takes the
    /// next one the hotel has free. A batch the catalog refuses whole is gone through draft by
    /// draft, each checked together with those taken before it, so a draft that clashes with
    /// another of the batch (a badge code twice) is the one refused.
    /// </summary>
    private async Task<Dictionary<string, ContentWritten>> PublishAsync(
        List<(string Key, AchievementDefinition Draft)> drafts,
        Dictionary<int, AchievementDefinition> stored,
        ContentActor actor,
        string reason,
        bool dryRun,
        CancellationToken ct
    )
    {
        var answers = new Dictionary<string, ContentWritten>(StringComparer.Ordinal);
        // Above Habbo's own numbers, which a hotel's older achievements still have.
        var first = Math.Max(
            CustomNumbers.ACHIEVEMENT_START,
            stored.Keys.DefaultIfEmpty().Max() + 1
        );
        var taken = Numbered(drafts.Select(x => x.Draft), first);

        if (await RefusalAsync(taken, actor, ct).ConfigureAwait(false) is not null)
        {
            taken = [];

            foreach (var (key, draft) in drafts)
            {
                var with = taken.AddRange(Numbered([draft], first + Added(taken)));

                if (await RefusalAsync(with, actor, ct).ConfigureAwait(false) is { } why)
                    answers[key] = ContentWritten.Refused(key, why);
                else
                    taken = with;
            }
        }

        // The drafts taken, in the order they came: refused ones aside, one for one.
        foreach (
            var ((key, draft), definition) in drafts
                .Where(x => !answers.ContainsKey(x.Key))
                .Zip(taken)
        )
            // A dry run has no id for a definition it would add.
            answers[key] = ContentWritten.Done(
                key,
                dryRun && draft.Id == UNNUMBERED ? string.Empty : TargetOf(definition.Id)
            );

        if (!dryRun && !taken.IsEmpty)
            await catalog
                .ImportAsync(taken, apply: true, actor.Name, reason, OperationOf(reason, taken), ct)
                .ConfigureAwait(false);

        return answers;

        int Added(ImmutableArray<AchievementDefinition> definitions) =>
            definitions.Count(x => !stored.ContainsKey(x.Id));
    }

    /// <summary>The drafts with the ones the hotel has yet to number numbered from <paramref name="next"/>.</summary>
    private static ImmutableArray<AchievementDefinition> Numbered(
        IEnumerable<AchievementDefinition> drafts,
        int next
    ) => [.. drafts.Select(x => x.Id == UNNUMBERED ? x with { Id = next++ } : x)];

    /// <summary>Why the catalog does not take these together; null when it does. Nothing is published.</summary>
    private async Task<string?> RefusalAsync(
        ImmutableArray<AchievementDefinition> definitions,
        ContentActor actor,
        CancellationToken ct
    )
    {
        if (definitions.IsEmpty)
            return null;

        try
        {
            await catalog
                .ImportAsync(
                    definitions,
                    apply: false,
                    actor.Name,
                    CHECK_REASON,
                    CHECK_OPERATION,
                    ct
                )
                .ConfigureAwait(false);

            return null;
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException)
        {
            return ex.Message;
        }
    }

    private async Task<Dictionary<int, AchievementDefinition>> StoredByIdAsync(
        CancellationToken ct
    ) => (await catalog.StoredAsync(ct).ConfigureAwait(false)).ToDictionary(x => x.Id);

    /// <summary>
    /// The audit's id for publishing <paramref name="batch"/>: it names the request, so the same
    /// one is on record once. A batch is never the same twice, since a revision is published once.
    /// </summary>
    private static string OperationOf(string reason, ImmutableArray<AchievementDefinition> batch) =>
        "content:"
        + Convert.ToHexStringLower(
            SHA256.HashData(Encoding.UTF8.GetBytes(reason + "\n" + JsonSerializer.Serialize(batch)))
        )[..32];

    private static string By(ContentActor actor) =>
        actor.Player.Value > 0
            ? string.Create(CultureInfo.InvariantCulture, $"player {actor.Player.Value}")
            : "the hotel";

    /// <summary>
    /// The definition an item is, with what it leaves out at the definition's defaults. Throws
    /// <see cref="ArgumentException"/> for a reward in a currency that is none.
    /// </summary>
    private static AchievementDefinition DefinitionOf(
        AchievementContentItem item,
        int id,
        int revision
    ) =>
        new()
        {
            Id = id,
            Key = item.Key ?? string.Empty,
            Revision = revision,
            Category = (item.Category ?? string.Empty).Trim(),
            SubCategory = (item.SubCategory ?? string.Empty).Trim(),
            Order = item.Order ?? 0,
            DisplayMethod = item.DisplayMethod ?? 0,
            Source = (item.Source ?? string.Empty).Trim(),
            SourceVersion = item.SourceVersion ?? 1,
            Reducer = item.Reducer ?? default,
            UnitDivisor = item.UnitDivisor ?? 1,
            State = item.State ?? AchievementState.Enabled,
            ActiveFromUtc = Utc(item.ActiveFromUtc),
            ActiveUntilUtc = Utc(item.ActiveUntilUtc),
            Match = item.Match,
            Levels =
            [
                .. (item.Levels is { IsDefault: false } levels ? levels : []).Select(
                    level => new AchievementLevelDefinition
                    {
                        Requirement = level.Requirement ?? 0,
                        BadgeCode = (level.BadgeCode ?? string.Empty).Trim(),
                        Score = level.Score ?? DEFAULT_SCORE,
                        Rewards =
                        [
                            .. (
                                level.Rewards is { IsDefault: false } rewards ? rewards : []
                            ).Select(RewardOf),
                        ],
                    }
                ),
            ],
        };

    private static AchievementReward RewardOf(AchievementContentReward reward) =>
        new()
        {
            Handler = string.IsNullOrWhiteSpace(reward.Handler)
                ? AchievementReward.WALLET
                : reward.Handler.Trim(),
            Version = reward.Version ?? 1,
            Currency = string.IsNullOrWhiteSpace(reward.Currency)
                ? null
                : CurrencyKeys.KindOf(reward.Currency)
                    ?? throw new ArgumentException(
                        $"A reward names the currency {reward.Currency.Trim()}, which is none: a currency is credits, silver, emeralds, or activity_points and their number (activity_points:0)."
                    ),
            Amount = reward.Amount ?? 0,
            Payload = reward.Payload ?? NO_PAYLOAD,
        };

    /// <summary>A definition as an item, whole. A match that narrows nothing reads as none.</summary>
    private static AchievementContentItem ItemOf(AchievementDefinition definition) =>
        new(
            definition.Key,
            definition.Category,
            definition.SubCategory,
            definition.Order,
            definition.DisplayMethod,
            definition.Source,
            definition.SourceVersion,
            definition.Reducer,
            definition.UnitDivisor,
            definition.State,
            definition.ActiveFromUtc,
            definition.ActiveUntilUtc,
            definition.Match is { } match
            && (!match.Values.IsDefaultOrEmpty || match.ValueFrom != AchievementValueSource.Fact)
                ? match with
                {
                    Values = match.Values.IsDefault ? [] : match.Values,
                }
                : null,
            [
                .. (definition.Levels.IsDefault ? [] : definition.Levels).Select(
                    level => new AchievementContentLevel(
                        level.Requirement,
                        level.BadgeCode,
                        level.Score,
                        [
                            .. (level.Rewards.IsDefault ? [] : level.Rewards).Select(
                                reward => new AchievementContentReward(
                                    reward.Handler,
                                    reward.Version,
                                    reward.Currency is { } kind ? CurrencyKeys.KeyOf(kind) : null,
                                    reward.Amount,
                                    reward.Payload
                                )
                            ),
                        ]
                    )
                ),
            ]
        );

    /// <summary>
    /// A time a pack wrote with an offset, in UTC as a definition holds one. A time with no zone
    /// is left as it is, for the catalog to refuse: nothing says which instant it means.
    /// </summary>
    private static DateTime? Utc(DateTime? time) =>
        time is { Kind: DateTimeKind.Local } local ? local.ToUniversalTime() : time;
}
