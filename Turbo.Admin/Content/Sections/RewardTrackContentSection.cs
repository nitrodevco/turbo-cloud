using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Furniture.Snapshots;
using Turbo.Primitives.Players.Permissions;
using Turbo.Primitives.Plugins.Content;
using Turbo.Primitives.Quests.Enums;
using Turbo.Primitives.Quests.RewardTracks;

namespace Turbo.Admin.Content.Sections;

/// <summary>
/// The hotel's reward tracks as plugin content (<c>content/reward-tracks.json</c>), by their id,
/// each whole: its premium, its tasks with their levels and its prizes, saved through
/// <see cref="AdminRewardTracks"/> as a track staff save on the panel is. A furni prize names
/// its furni by classname, since the number the client draws it by is the hotel's own, and a
/// track waits for the furni the hotel lacks: a prize can neither be drawn nor given without
/// its furni. A track players have points on, or bought the premium of, is not taken back with
/// its plugin.
/// </summary>
internal sealed class RewardTrackContentSection(
    AdminRewardTracks tracks,
    IRewardTrackStore store,
    IFurnitureDefinitionProvider definitions
) : JsonContentSection<RewardTrackContentItem>
{
    public const string NAME = ContentNames.REWARD_TRACKS;

    private const string GONE = "The track it was is gone.";
    private const string IN_PROGRESS = "Players have points on it or bought its premium.";

    private const double NO_BOOST = 1;
    private const int ONE = 1;

    public override string Name => NAME;

    public override string Title => "Reward tracks";

    /// <summary>After the furniture its prizes are, and the achievements beside it in the Progression menu.</summary>
    public override int Order => 75;

    /// <summary>Reward tracks have one node, to see and to change them.</summary>
    public override string InstallNode => PermissionNodes.Admin.REWARD_TRACKS_MANAGE;

    public override string ExportNode => PermissionNodes.Admin.REWARD_TRACKS_MANAGE;

    protected override string KeyOf(RewardTrackContentItem item) => item.Id!;

    protected override RewardTrackContentItem Normalize(RewardTrackContentItem item)
    {
        var id = (item.Id ?? string.Empty).Trim();

        if (id.Length == 0)
            throw new ArgumentException("It has no id.");

        return new RewardTrackContentItem(
            id,
            (item.Theme ?? string.Empty).Trim(),
            item.Enabled ?? true,
            Utc(item.StartsAt),
            Utc(item.EndsAt),
            item.Premium is { } premium
                ? new RewardTrackContentPremium(
                    premium.TaskPointsBoost ?? NO_BOOST,
                    premium.InstantPoints ?? 0,
                    premium.CostCredits ?? 0,
                    premium.CostDiamonds ?? 0
                )
                : null,
            [.. (item.Tasks ?? []).Select(Normalize)],
            [.. (item.Prizes ?? []).Select(Normalize)]
        );
    }

    public override Task<ImmutableArray<ContentRow>> ReadAsync(
        ContentLookup? lookup,
        CancellationToken ct
    )
    {
        var keys = lookup?.Keys.ToHashSet(StringComparer.Ordinal);
        var ids = lookup?.TargetIds.ToHashSet(StringComparer.Ordinal);

        return Task.FromResult<ImmutableArray<ContentRow>>([
            .. store
                .Tracks.Where(x => lookup is null || keys!.Contains(x.Id) || ids!.Contains(x.Id))
                // A track is its id: saved again, it is the same track under a new row.
                .Select(x => new ContentRow(x.Id, x.Id, ValueOf(ItemOf(x)))),
        ]);
    }

    public override Task<ImmutableDictionary<string, ImmutableArray<string>>> MissingAsync(
        ImmutableArray<ContentItem> items,
        PluginContentOptions options,
        CancellationToken ct
    )
    {
        var missing = ImmutableDictionary.CreateBuilder<string, ImmutableArray<string>>(
            StringComparer.Ordinal
        );

        foreach (var item in items)
        {
            ImmutableArray<string> names =
            [
                .. (ItemOf(item.Value).Prizes ?? [])
                    .Where(x => KindOf(x.Type) is not null)
                    .SelectMany(x => new[] { x.Reward, x.Gives })
                    .OfType<string>()
                    .Where(x => x.Length > 0 && definitions.TryGetDefinitionByName(x) is null)
                    .Distinct(StringComparer.Ordinal)
                    .Select(ContentNames.Furni),
            ];

            if (!names.IsEmpty)
                missing[item.Key] = names;
        }

        return Task.FromResult(missing.ToImmutable());
    }

    public override async Task<ImmutableArray<ContentWritten>> WriteAsync(
        ContentBatch batch,
        CancellationToken ct
    )
    {
        var answers = new Dictionary<string, ContentWritten>(StringComparer.Ordinal);
        var drafts = new List<(ContentWrite Write, RewardTrackDefinition Track)>(
            batch.Items.Length
        );

        foreach (var write in batch.Items)
        {
            if (write.TargetId is { } target && tracks.Get(target) is null)
            {
                answers[write.Key] = ContentWritten.Refused(write.Key, GONE);
                continue;
            }

            try
            {
                drafts.Add((write, DefinitionOf(ItemOf(write.Value))));
            }
            catch (ArgumentException ex)
            {
                answers[write.Key] = ContentWritten.Refused(write.Key, ex.Message);
            }
        }

        var refusals = await tracks
            .SaveManyAsync(
                [.. drafts.Select(x => x.Track)],
                batch.Actor.Player,
                batch.Actor.PluginKey,
                batch.DryRun,
                ct
            )
            .ConfigureAwait(false);

        foreach (var ((write, track), refusal) in drafts.Zip(refusals))
            answers[write.Key] = refusal is { } why
                ? ContentWritten.Refused(write.Key, $"The track's rules refuse it: {why}.")
                // A dry run has no row for a track it would add.
                : ContentWritten.Done(
                    write.Key,
                    batch.DryRun && write.TargetId is null ? string.Empty : track.Id
                );

        return [.. batch.Items.Select(x => answers[x.Key])];
    }

    public override async Task<ImmutableArray<ContentWritten>> RemoveAsync(
        ImmutableArray<ContentRow> rows,
        ContentActor actor,
        bool dryRun,
        CancellationToken ct
    )
    {
        var ids = rows.Select(x => x.TargetId).Distinct(StringComparer.Ordinal).ToList();
        var held = await tracks.InProgressAsync(ids, ct).ConfigureAwait(false);
        var free = ids.Where(x => !held.Contains(x)).ToList();

        if (!dryRun && free.Count > 0)
            await tracks
                .DeleteManyAsync(free, actor.Player, actor.PluginKey, ct)
                .ConfigureAwait(false);

        return
        [
            .. rows.Select(row =>
                held.Contains(row.TargetId)
                    ? ContentWritten.Refused(row.Key, IN_PROGRESS)
                    : ContentWritten.Done(row.Key, row.TargetId)
            ),
        ];
    }

    private static RewardTrackContentTask Normalize(RewardTrackContentTask task) =>
        new(
            (task.Id ?? string.Empty).Trim(),
            (task.ActionType ?? string.Empty).Trim(),
            task.Parameter ?? string.Empty,
            task.Premium ?? false,
            [
                .. (task.Levels ?? []).Select(level => new RewardTrackContentLevel(
                    level.RequiredCount ?? 0,
                    level.Points ?? 0,
                    level.Premium ?? false
                )),
            ]
        );

    private static RewardTrackContentPrize Normalize(RewardTrackContentPrize prize)
    {
        var id = (prize.Id ?? string.Empty).Trim();

        if (prize.Type is not { } type)
            throw new ArgumentException($"Prize {id} has no type.");

        var furni = KindOf(type) is not null;

        return new RewardTrackContentPrize(
            id,
            prize.RequiredPoints ?? 0,
            type,
            (prize.Reward ?? string.Empty).Trim(),
            // Only a furni prize gives another furni than it draws.
            furni && prize.Gives?.Trim() is { Length: > 0 } gives
                ? gives
                : null,
            prize.ExtraParams ?? string.Empty,
            prize.Amount ?? ONE,
            prize.Premium ?? false,
            (prize.Name ?? string.Empty).Trim()
        );
    }

    /// <summary>
    /// One of the hotel's tracks as a pack would hold it. A furni prize names the furni drawn
    /// and the furni given by classname; one whose furni the hotel no longer has names none.
    /// </summary>
    private RewardTrackContentItem ItemOf(RewardTrackDefinition track) =>
        Normalize(
            new RewardTrackContentItem(
                track.Id,
                track.Theme,
                track.Enabled,
                track.StartsAt,
                track.EndsAt,
                track.Premium is { } premium
                    ? new RewardTrackContentPremium(
                        premium.TaskPointsBoost,
                        premium.InstantPoints,
                        premium.CostCredits,
                        premium.CostDiamonds
                    )
                    : null,
                [
                    .. track.Tasks.Select(task => new RewardTrackContentTask(
                        task.Id,
                        task.ActionType,
                        task.Parameter,
                        task.Premium,
                        [
                            .. task.Levels.Select(level => new RewardTrackContentLevel(
                                level.RequiredCount,
                                level.Points,
                                level.Premium
                            )),
                        ]
                    )),
                ],
                [
                    .. track.Prizes.Select(prize => new RewardTrackContentPrize(
                        prize.Id,
                        prize.RequiredPoints,
                        prize.ProductType,
                        KindOf(prize.ProductType) is { } kind
                            ? DrawnBy(prize, kind)
                            : prize.RewardTypeId,
                        prize.FurnitureDefinitionId is { } given
                            ? definitions.TryGetDefinition(given)?.Name
                            : null,
                        prize.ExtraParams,
                        prize.Amount,
                        prize.Premium,
                        prize.Name
                    )),
                ]
            )
        );

    /// <summary>The classname of the furni a furni prize draws; empty when its number is no furni of its kind here.</summary>
    private string DrawnBy(RewardTrackPrizeDefinition prize, ProductType kind) =>
        int.TryParse(
            prize.RewardTypeId,
            NumberStyles.None,
            CultureInfo.InvariantCulture,
            out var spriteId
        )
            ? definitions.TryGetDefinitionBySprite(kind, spriteId)?.Name ?? string.Empty
            : string.Empty;

    /// <summary>
    /// The track an item is, its furni prizes drawing and giving the hotel's furni of those
    /// classnames. Throws <see cref="ArgumentException"/> for a furni prize that names no furni
    /// of its kind here.
    /// </summary>
    private RewardTrackDefinition DefinitionOf(RewardTrackContentItem item) =>
        new()
        {
            Id = item.Id!,
            Theme = item.Theme!,
            Enabled = item.Enabled!.Value,
            StartsAt = item.StartsAt,
            EndsAt = item.EndsAt,
            Premium = item.Premium is { } premium
                ? new()
                {
                    TaskPointsBoost = premium.TaskPointsBoost!.Value,
                    InstantPoints = premium.InstantPoints!.Value,
                    CostCredits = premium.CostCredits!.Value,
                    CostDiamonds = premium.CostDiamonds!.Value,
                }
                : null,
            Tasks =
            [
                .. item.Tasks!.Value.Select(task => new RewardTrackTaskDefinition
                {
                    Id = task.Id!,
                    ActionType = task.ActionType!,
                    Parameter = task.Parameter!,
                    Premium = task.Premium!.Value,
                    Levels =
                    [
                        .. task.Levels!.Value.Select(level => new RewardTrackTaskLevelDefinition
                        {
                            RequiredCount = level.RequiredCount!.Value,
                            Points = level.Points!.Value,
                            Premium = level.Premium!.Value,
                        }),
                    ],
                }),
            ],
            Prizes = [.. item.Prizes!.Value.Select(PrizeOf)],
        };

    private RewardTrackPrizeDefinition PrizeOf(RewardTrackContentPrize prize)
    {
        var kind = KindOf(prize.Type);

        return new()
        {
            Id = prize.Id!,
            RequiredPoints = prize.RequiredPoints!.Value,
            ProductType = prize.Type!.Value,
            RewardTypeId = kind is { } drawn
                ? FurniOf(prize, prize.Reward!, drawn)
                    .SpriteId.ToString(CultureInfo.InvariantCulture)
                : prize.Reward!,
            ExtraParams = prize.ExtraParams!,
            Amount = prize.Amount!.Value,
            Premium = prize.Premium!.Value,
            // What is given may be of either kind: the client only draws the other.
            FurnitureDefinitionId = prize.Gives is { } gives
                ? FurniOf(prize, gives, null).Id
                : null,
            Name = prize.Name!,
        };
    }

    /// <summary>The hotel's furni called <paramref name="className"/>, of <paramref name="kind"/> when one is asked.</summary>
    private FurnitureDefinitionSnapshot FurniOf(
        RewardTrackContentPrize prize,
        string className,
        ProductType? kind
    ) =>
        definitions.TryGetDefinitionByName(className) is { } definition
        && (kind is null || definition.ProductType == kind)
            ? definition
            : throw new ArgumentException(
                className.Length == 0 ? $"Prize {prize.Id} names no furni."
                : kind is null ? $"Prize {prize.Id}: the hotel has no furni called {className}."
                : $"Prize {prize.Id}: the hotel has no {(kind == ProductType.Wall ? "wall" : "floor")} furni called {className}."
            );

    /// <summary>The furni kind a prize type draws; null for a prize that is no furni.</summary>
    private static ProductType? KindOf(ProductDisplayType? type) =>
        type switch
        {
            ProductDisplayType.FloorItem => ProductType.Floor,
            ProductDisplayType.WallItem => ProductType.Wall,
            _ => null,
        };

    /// <summary>
    /// A time in UTC, to the microsecond the database keeps. One a pack wrote with no zone is
    /// read as UTC, as the store reads it.
    /// </summary>
    private static DateTime? Utc(DateTime? time)
    {
        if (time is not { } value)
            return null;

        var utc = value.Kind == DateTimeKind.Local ? value.ToUniversalTime() : value;

        return new DateTime(utc.Ticks - utc.Ticks % TimeSpan.TicksPerMicrosecond, DateTimeKind.Utc);
    }
}
