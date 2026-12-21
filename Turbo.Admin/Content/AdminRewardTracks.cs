using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Orleans;
using Turbo.Admin.Api.Contracts;
using Turbo.Admin.Commands;
using Turbo.Database.Context;
using Turbo.Primitives.Commands;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Furniture.Snapshots;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Orleans;
using Turbo.Primitives.Players;
using Turbo.Primitives.Quests;
using Turbo.Primitives.Quests.Enums;
using Turbo.Primitives.Quests.RewardTracks;

namespace Turbo.Admin.Content;

/// <summary>
/// The hotel's reward tracks as staff and plugins change them: saving, removing and ordering
/// them, and reading them again. Every change is written to the command log as
/// <c>rewardtracks &lt;what&gt; &lt;track ids&gt;</c> from the <c>panel</c>, or from
/// <c>plugin</c> with <c>for &lt;plugin key&gt;</c> after the ids when a plugin's content made
/// it, and the players online are sent the tracks again with <c>reload</c> set, so nobody needs
/// a restart or a new login.
/// </summary>
public sealed class AdminRewardTracks(
    IRewardTrackStore store,
    IFurnitureDefinitionProvider definitions,
    ISessionGateway sessions,
    IGrainFactory grainFactory,
    IDbContextFactory<TurboDbContext> dbCtxFactory,
    AdminActionLog actions,
    TimeProvider time,
    ILogger<AdminRewardTracks> logger
)
{
    public const string COMMAND = "rewardtracks";

    private const string GENERIC_BOT_TYPE = "GENERIC";

    public IReadOnlyList<RewardTrackListItem> List()
    {
        var now = time.GetUtcNow().UtcDateTime;

        return
        [
            .. store.Tracks.Select(x => new RewardTrackListItem(
                x.Id,
                x.Theme,
                x.Enabled,
                x.StartsAt,
                x.EndsAt,
                x.IsLiveAt(now),
                x.Premium is not null,
                x.Tasks.Count,
                x.Tasks.Sum(t => t.Levels.Count),
                x.Prizes.Count,
                x.Prizes.Count == 0 ? 0 : x.Prizes.Max(p => p.RequiredPoints)
            )),
        ];
    }

    public RewardTrackDefinition? Get(string trackId) =>
        store.Tracks.FirstOrDefault(x => x.Id == trackId);

    /// <summary>What the hotel cannot do of a track: tasks it does not count, prizes it cannot give.</summary>
    public string[] Warnings(RewardTrackDefinition track) =>
        [
            .. track
                .Tasks.Where(x =>
                    !RewardTrackActionTypes.ALL.Contains(
                        x.ActionType,
                        StringComparer.OrdinalIgnoreCase
                    )
                )
                .Select(x => $"task {x.Id}: the server does not count {x.ActionType}"),
            .. track
                .Tasks.Where(x =>
                    string.Equals(
                        x.ActionType,
                        RewardTrackActionTypes.CUSTOM_WIRED_ACTION,
                        StringComparison.OrdinalIgnoreCase
                    )
                )
                .Select(x =>
                    $"task {x.Id}: counted only by a wired Progress Reward Track box naming {track.Id}/{x.Id}"
                ),
            .. track
                .Prizes.Select(x => (x.Id, Problem: GiveProblem(x)))
                .Where(x => x.Problem is not null)
                .Select(x => $"prize {x.Id}: {x.Problem}"),
        ];

    /// <summary>
    /// The furni each furni prize gives here (the definition it names to give, else the one it
    /// draws), so the panel can show what the prize is.
    /// </summary>
    public RewardTrackPrizeFurni[] PrizeFurni(RewardTrackDefinition track) =>
        [
            .. track
                .Prizes.Select(x => (x.Id, Definition: FurniOf(x)))
                .Where(x => x.Definition is not null)
                .Select(x => new RewardTrackPrizeFurni(x.Id, x.Definition!.Id, x.Definition.Name)),
        ];

    /// <summary>Saves one track; throws <see cref="ArgumentException"/> with why for one the rules refuse.</summary>
    public async Task<RewardTrackDefinition> SaveAsync(
        PlayerId staff,
        RewardTrackDefinition track,
        CancellationToken ct
    )
    {
        var saved = await SaveManyAsync([track], staff, pluginKey: null, dryRun: false, ct)
            .ConfigureAwait(false);

        return saved[0] is { } problem ? throw new ArgumentException(problem) : Get(track.Id)!;
    }

    /// <summary>
    /// Saves tracks as one change, each added or replacing the track of its id, and answers
    /// each in the order given: null, or why the rules refuse it
    /// (<see cref="RewardTrackRules.Problem"/>). Each is checked with the hotel's other tracks and
    /// the ones taken before it; a refused one is left out and the others are saved. On a dry
    /// run nothing is saved. <paramref name="pluginKey"/> names the plugin whose content the
    /// tracks are, for the command log; null for a change staff made on the panel.
    /// </summary>
    public async Task<ImmutableArray<string?>> SaveManyAsync(
        IReadOnlyList<RewardTrackDefinition> tracks,
        PlayerId staff,
        string? pluginKey,
        bool dryRun,
        CancellationToken ct
    )
    {
        var taken = new List<RewardTrackDefinition>(tracks.Count);
        var answers = ImmutableArray.CreateBuilder<string?>(tracks.Count);

        foreach (var track in tracks)
        {
            var replaced = taken.Select(x => x.Id).Append(track.Id).ToHashSet();
            var problem = RewardTrackRules.Problem([
                .. store.Tracks.Where(x => !replaced.Contains(x.Id)),
                .. taken,
                track,
            ]);

            answers.Add(problem);

            if (problem is null)
                taken.Add(track);
        }

        if (!dryRun && taken.Count > 0)
        {
            await store.SaveAsync(taken, ct).ConfigureAwait(false);
            await ChangedAsync(staff, pluginKey, "save", [.. taken.Select(x => x.Id)], ct)
                .ConfigureAwait(false);
        }

        return answers.MoveToImmutable();
    }

    public async Task<bool> DeleteAsync(PlayerId staff, string trackId, CancellationToken ct) =>
        (await DeleteManyAsync([trackId], staff, pluginKey: null, ct).ConfigureAwait(false))[0];

    /// <summary>
    /// Removes tracks as one change, each answering whether it was there to remove, in the order
    /// given. Players' progress on a removed track stays, for a track of the same id.
    /// </summary>
    public async Task<ImmutableArray<bool>> DeleteManyAsync(
        IReadOnlyList<string> trackIds,
        PlayerId staff,
        string? pluginKey,
        CancellationToken ct
    )
    {
        var answers = ImmutableArray.CreateBuilder<bool>(trackIds.Count);

        foreach (var trackId in trackIds)
            answers.Add(await store.DeleteAsync(trackId, ct).ConfigureAwait(false));

        var removed = trackIds.Where((_, i) => answers[i]).ToList();

        if (removed.Count > 0)
            await ChangedAsync(staff, pluginKey, "delete", removed, ct).ConfigureAwait(false);

        return answers.MoveToImmutable();
    }

    /// <summary>
    /// Which of these tracks a player has points on or bought the premium of: a track somebody
    /// is on is theirs to finish.
    /// </summary>
    public async Task<HashSet<string>> InProgressAsync(
        IReadOnlyCollection<string> trackIds,
        CancellationToken ct
    )
    {
        var db = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbScope = db.ConfigureAwait(false);

        return
        [
            .. await db
                .PlayerRewardTracks.AsNoTracking()
                .Where(x => trackIds.Contains(x.TrackId) && (x.Points > 0 || x.Premium))
                .Select(x => x.TrackId)
                .Distinct()
                .ToListAsync(ct)
                .ConfigureAwait(false),
        ];
    }

    /// <summary>
    /// Puts the tracks in this order: the order players are sent them, which the Progression
    /// menu lists its track items in after Introduction (AS3 ProgMenuController.onRewardTracks).
    /// </summary>
    public async Task<IReadOnlyList<RewardTrackListItem>> ReorderAsync(
        PlayerId staff,
        IReadOnlyList<string> trackIds,
        CancellationToken ct
    )
    {
        await store.ReorderAsync(trackIds, ct).ConfigureAwait(false);
        await ChangedAsync(staff, pluginKey: null, "order", trackIds, ct).ConfigureAwait(false);

        return List();
    }

    public async Task ReloadAsync(PlayerId staff, CancellationToken ct)
    {
        await store.ReloadAsync(ct).ConfigureAwait(false);
        await ChangedAsync(staff, pluginKey: null, "reload", [], ct).ConfigureAwait(false);
    }

    private static ProductType? FurniKind(RewardTrackPrizeDefinition prize) =>
        prize.ProductType switch
        {
            ProductDisplayType.FloorItem => ProductType.Floor,
            ProductDisplayType.WallItem => ProductType.Wall,
            _ => null,
        };

    /// <summary>The furni a furni prize gives, as <c>PlayerRewardTrackGrain</c> gives it, or null.</summary>
    private FurnitureDefinitionSnapshot? FurniOf(RewardTrackPrizeDefinition prize) =>
        FurniKind(prize) is not { } kind ? null
        : prize.FurnitureDefinitionId is { } id ? definitions.TryGetDefinition(id)
        : int.TryParse(
            prize.RewardTypeId,
            NumberStyles.None,
            CultureInfo.InvariantCulture,
            out var typeId
        )
            ? definitions.TryGetDefinition(kind, typeId)
        : null;

    /// <summary>Why the server cannot give a prize, as <c>PlayerRewardTrackGrain</c> gives them, or null.</summary>
    private string? GiveProblem(RewardTrackPrizeDefinition prize)
    {
        var number = int.TryParse(
            prize.RewardTypeId,
            NumberStyles.None,
            CultureInfo.InvariantCulture,
            out var id
        );

        return prize.ProductType switch
        {
            ProductDisplayType.ActivityPoints or ProductDisplayType.Habbicon when !number =>
                $"{prize.RewardTypeId} is not a number",
            ProductDisplayType.ActivityPoints or ProductDisplayType.Habbicon => null,
            ProductDisplayType.Badge when prize.RewardTypeId.Length == 0 => "no badge code",
            ProductDisplayType.Badge => null,
            ProductDisplayType.FloorItem or ProductDisplayType.WallItem => FurniOf(prize) is null
                ? "it names no furni this hotel has"
                : null,
            ProductDisplayType.Pet when prize.ExtraParams.Length == 0 => "a pet with no figure",
            ProductDisplayType.Pet => null,
            ProductDisplayType.Bot
                when prize.ExtraParams.Length > 0
                    && (
                        prize.RewardTypeId.Length == 0
                        || string.Equals(
                            prize.RewardTypeId,
                            GENERIC_BOT_TYPE,
                            StringComparison.OrdinalIgnoreCase
                        )
                    ) => null,
            _ => $"product type {(short)prize.ProductType} cannot be given",
        };
    }

    /// <summary>
    /// Logs the change and sends the players online the tracks again. One a plugin's content
    /// made is logged from <see cref="AdminActionLog.PLUGIN_SOURCE"/>, with the plugin named
    /// after the tracks.
    /// </summary>
    private async Task ChangedAsync(
        PlayerId staff,
        string? pluginKey,
        string what,
        IReadOnlyList<string> trackIds,
        CancellationToken ct
    )
    {
        await actions
            .WriteAsync(
                COMMAND,
                staff,
                string.Join(
                    ' ',
                    [what, .. trackIds, .. pluginKey is null ? [] : new[] { "for", pluginKey }]
                ),
                CommandOutcome.Completed,
                pluginKey is null ? AdminActionLog.SOURCE : AdminActionLog.PLUGIN_SOURCE,
                ct
            )
            .ConfigureAwait(false);

        foreach (var playerId in sessions.GetOnlinePlayerIds())
            grainFactory
                .GetPlayerRewardTrackGrain(playerId)
                .ReloadTracksAsync(CancellationToken.None)
                .LogAndForget(logger, "send player {PlayerId} the changed reward tracks", playerId);
    }
}
