using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Orleans;
using Turbo.Achievements.Configuration;
using Turbo.Database.Context;
using Turbo.Database.Entities.Achievements;
using Turbo.Primitives.Achievements;
using Turbo.Primitives.Achievements.Enums;
using Turbo.Primitives.Achievements.Grains;
using Turbo.Primitives.Achievements.Snapshots;
using Turbo.Primitives.Furniture;
using Turbo.Primitives.Furniture.Interactions;
using Turbo.Primitives.Messages.Outgoing.Game.Lobby;
using Turbo.Primitives.Orleans;
using Turbo.Primitives.Players;
using Turbo.Primitives.Rooms;
using Turbo.Primitives.Rooms.Object;

namespace Turbo.Achievements.Grains;

/// <summary>
/// A player's resolutions, write-through: each is saved before its furni or its owner is told.
/// It keeps nothing in memory. A furni asks about its own row, rarely, so every call reads it
/// again. Whether a level was reached is read from the player's achievement progress, not from
/// what this grain was told, so a tell lost on the way is made up for at the furni's next one.
/// Nothing awaits this grain: the rooms and the achievement grain only tell it things.
/// </summary>
internal sealed class PlayerResolutionGrain : Grain, IPlayerResolutionGrain
{
    /// <summary>
    /// How many a furni offers when its definition names none: what the client's picker has room
    /// for, four rows of five. Its grid does not scroll.
    /// </summary>
    private const int DEFAULT_CHOICES = 20;

    private readonly IDbContextFactory<TurboDbContext> _dbCtxFactory;
    private readonly AchievementConfig _config;
    private readonly IGrainFactory _grainFactory;
    private readonly IAchievementCatalog _catalog;
    private readonly TimeProvider _time;
    private readonly ILogger<IPlayerResolutionGrain> _logger;

    private readonly PlayerResolutionLiveState _state;

    public PlayerResolutionGrain(
        IDbContextFactory<TurboDbContext> dbCtxFactory,
        IOptions<AchievementConfig> config,
        IGrainFactory grainFactory,
        IAchievementCatalog catalog,
        TimeProvider time,
        ILogger<IPlayerResolutionGrain> logger
    )
    {
        _dbCtxFactory = dbCtxFactory;
        _config = config.Value;
        _grainFactory = grainFactory;
        _catalog = catalog;
        _time = time;
        _logger = logger;

        _state = new() { PlayerId = this.GetPlayerId() };
    }

    public async Task OpenAsync(ResolutionFurniSnapshot furni, CancellationToken ct)
    {
        await using var db = await _dbCtxFactory.CreateDbContextAsync(ct);

        var resolution = await ReadAsync(db, furni.ItemId, ct);

        // Never made, and the hotel's date for this furni has passed: it can no longer be.
        if (resolution is null && EndsAt(furni) <= Now)
        {
            Show(furni.RoomId, furni.ItemId, new() { State = ResolutionStates.FAILED });

            return;
        }

        await ShowAsync(furni.RoomId, furni.ItemId, resolution, ct);

        if (resolution is null)
            await _grainFactory.SendComposerToPlayerAsync(
                _state.PlayerId,
                new AchievementResolutionsMessageComposer
                {
                    ObjectId = furni.ItemId,
                    Achievements = await GetChoicesAsync(db, furni, ct),
                    SecondsLeft = SecondsUntil(EndsAt(furni)),
                },
                ct
            );
        else
            await SendProgressAsync(db, resolution, ct);
    }

    public async Task MakeAsync(
        ResolutionFurniSnapshot furni,
        int achievementId,
        CancellationToken ct
    )
    {
        await using var db = await _dbCtxFactory.CreateDbContextAsync(ct);

        var resolution = await ReadAsync(db, furni.ItemId, ct);
        var endsAt = EndsAt(furni);
        var choice = (await GetChoicesAsync(db, furni, ct)).FirstOrDefault(x =>
            x.AchievementId == achievementId
        );

        if (
            resolution is not null
            || endsAt <= Now
            || choice is not { State: ResolutionChoiceState.Available }
        )
        {
            _logger.LogWarning(
                "Rejected resolution for achievement {AchievementId} on item {ItemId} by player {PlayerId}: {Reason}",
                achievementId,
                furni.ItemId,
                _state.PlayerId,
                resolution is not null ? "it has one"
                    : endsAt <= Now ? "its time is up"
                    : choice?.State.ToString() ?? "not offered"
            );

            return;
        }

        resolution = new()
        {
            ItemEntityId = furni.ItemId.Value,
            PlayerEntityId = _state.PlayerId.Value,
            AchievementId = achievementId,
            Level = choice.RequiredLevel,
            BadgeCode = choice.BadgeCode,
            EndsAt = endsAt,
        };

        db.PlayerResolutions.Add(resolution);

        await db.SaveChangesAsync(ct);
        await ShowAsync(furni.RoomId, furni.ItemId, resolution, ct);
        await SendProgressAsync(db, resolution, ct);
    }

    public async Task ResetAsync(ResolutionFurniSnapshot furni, CancellationToken ct)
    {
        await using var db = await _dbCtxFactory.CreateDbContextAsync(ct);

        var resolution = await ReadAsync(db, furni.ItemId, ct);

        // One that was reached, or ran out of time, stays what it became.
        if (resolution is not null && StateOf(resolution) == ResolutionStates.IN_PROGRESS)
        {
            db.PlayerResolutions.Remove(resolution);

            await db.SaveChangesAsync(ct);

            resolution = null;
        }

        await ShowAsync(furni.RoomId, furni.ItemId, resolution, ct);
    }

    public async Task SettleAsync(ResolutionFurniSnapshot furni, CancellationToken ct)
    {
        await using var db = await _dbCtxFactory.CreateDbContextAsync(ct);

        await ShowAsync(furni.RoomId, furni.ItemId, await ReadAsync(db, furni.ItemId, ct), ct);
    }

    public async Task OnLevelCompletedAsync(int achievementId, CancellationToken ct)
    {
        await using var db = await _dbCtxFactory.CreateDbContextAsync(ct);

        var open = await db
            .PlayerResolutions.Include(x => x.ItemEntity)
            .Where(x =>
                x.PlayerEntityId == _state.PlayerId.Value
                && x.AchievementId == achievementId
                && x.ReachedAt == null
                && x.ItemEntity!.PlayerEntityId == _state.PlayerId.Value
            )
            .ToListAsync(ct);
        var reached = new List<PlayerResolutionEntity>();

        foreach (var resolution in open)
            if (await MarkReachedAsync(db, resolution, ct))
                reached.Add(resolution);

        if (reached.All(x => x.ItemEntity?.RoomEntityId is null))
            return;

        // A furni in an inventory or in a room that is not loaded learns it when it is next placed
        // or its room loads; a room is not loaded for it.
        var loaded = await _grainFactory.GetRoomDirectoryGrain().GetActiveRoomIdsAsync(ct);

        foreach (var resolution in reached)
            if (
                resolution.ItemEntity?.RoomEntityId is { } roomId
                && loaded.Contains(RoomId.Parse(roomId))
            )
                await ShowAsync(RoomId.Parse(roomId), resolution.ItemEntityId, resolution, ct);
    }

    private DateTime Now => _time.GetUtcNow().UtcDateTime;

    /// <summary>When a resolution made on this furni now is over.</summary>
    private DateTime EndsAt(ResolutionFurniSnapshot furni) =>
        furni.EndsAtUtc ?? Now.AddDays(_config.ResolutionDays);

    private int SecondsUntil(DateTime endsAt) =>
        (int)Math.Clamp(Math.Ceiling((endsAt - Now).TotalSeconds), 0, int.MaxValue);

    private int StateOf(PlayerResolutionEntity? resolution) =>
        resolution switch
        {
            null => ResolutionStates.NOT_STARTED,
            { ReachedAt: not null } => ResolutionStates.ACHIEVED,
            _ when resolution.EndsAt <= Now => ResolutionStates.FAILED,
            _ => ResolutionStates.IN_PROGRESS,
        };

    /// <summary>
    /// The furni's resolution as it stands now, or null when it has none. One that another player
    /// left running on it, or whose achievement is gone, is dropped.
    /// </summary>
    private async Task<PlayerResolutionEntity?> ReadAsync(
        TurboDbContext db,
        RoomObjectId itemId,
        CancellationToken ct
    )
    {
        var resolution = await db.PlayerResolutions.FindAsync([itemId.Value], ct);

        if (resolution is null or { ReachedAt: not null })
            return resolution;

        var isMine = resolution.PlayerEntityId == _state.PlayerId.Value;

        if (isMine && await MarkReachedAsync(db, resolution, ct))
            return resolution;

        if (
            StateOf(resolution) != ResolutionStates.IN_PROGRESS
            || (isMine && TargetOf(resolution) is not null)
        )
            return resolution;

        db.PlayerResolutions.Remove(resolution);

        await db.SaveChangesAsync(ct);

        return null;
    }

    /// <summary>The level a resolution is to reach, and its achievement; null when the catalogue no longer has it.</summary>
    private (AchievementDefinition Definition, AchievementLevelDefinition Level)? TargetOf(
        PlayerResolutionEntity resolution
    ) =>
        _catalog.Current.FirstOrDefault(x => x.Id == resolution.AchievementId) is { } definition
        && resolution.Level <= definition.Levels.Length
            ? (definition, definition.Levels[resolution.Level - 1])
            : null;

    /// <summary>
    /// Saves that the level was reached in time, once, and congratulates the player. False while
    /// it was not.
    /// </summary>
    private async Task<bool> MarkReachedAsync(
        TurboDbContext db,
        PlayerResolutionEntity resolution,
        CancellationToken ct
    )
    {
        var progress = await ProgressOfAsync(db, resolution, ct);

        if (
            progress?.LastLevelAtUtc is not { } reachedAt
            || progress.CompletedLevel < resolution.Level
            || reachedAt > resolution.EndsAt
        )
            return false;

        resolution.ReachedAt = reachedAt;

        await db.SaveChangesAsync(ct);

        var furniName = await db
            .Furnitures.Where(x => x.Id == resolution.ItemEntityId)
            .Select(x => x.FurnitureDefinitionEntity!.Name)
            .FirstOrDefaultAsync(ct);

        await _grainFactory.SendComposerToPlayerAsync(
            _state.PlayerId,
            new AchievementResolutionCompletedMessageComposer
            {
                FurniName = furniName ?? "",
                BadgeCode = resolution.BadgeCode,
            },
            ct
        );

        return true;
    }

    private static Task<AchievementProgressEntity?> ProgressOfAsync(
        TurboDbContext db,
        PlayerResolutionEntity resolution,
        CancellationToken ct
    ) =>
        db
            .AchievementProgress.AsNoTracking()
            .FirstOrDefaultAsync(
                x =>
                    x.PlayerId == resolution.PlayerEntityId
                    && x.AchievementId == resolution.AchievementId,
                ct
            );

    /// <summary>
    /// What the furni offers: the achievements its definition names, or else the first of the
    /// catalogue, that count for anything now. A player's place in a ranking is no progress
    /// towards a level, so those are never offered.
    /// </summary>
    private async Task<ImmutableArray<ResolutionChoiceSnapshot>> GetChoicesAsync(
        TurboDbContext db,
        ResolutionFurniSnapshot furni,
        CancellationToken ct
    )
    {
        var now = Now;
        var eligible = _catalog.Current.Where(x =>
            x.Reducer != AchievementReducer.Rank && x.Levels.Length > 0 && x.Accrues(now)
        );
        List<AchievementDefinition> offered = furni.Achievements.IsDefaultOrEmpty
            ? [.. eligible.Take(DEFAULT_CHOICES)]
            :
            [
                .. furni.Achievements.Join(
                    eligible,
                    key => key,
                    x => x.Key,
                    (_, x) => x,
                    StringComparer.OrdinalIgnoreCase
                ),
            ];
        var ids = offered.ConvertAll(x => x.Id);
        var earned = await db
            .AchievementProgress.AsNoTracking()
            .Where(x => x.PlayerId == _state.PlayerId.Value && ids.Contains(x.AchievementId))
            .ToDictionaryAsync(x => x.AchievementId, x => x.EarnedLevel, ct);
        var running = await db
            .PlayerResolutions.Where(x =>
                x.PlayerEntityId == _state.PlayerId.Value
                && x.ReachedAt == null
                && x.EndsAt > now
                && x.ItemEntity!.PlayerEntityId == _state.PlayerId.Value
            )
            .Select(x => x.AchievementId)
            .ToListAsync(ct);

        return
        [
            .. offered.Select(x =>
            {
                var level = Math.Clamp(earned.GetValueOrDefault(x.Id), 0, x.Levels.Length);
                var required = Math.Min(level + 1, x.Levels.Length);

                return new ResolutionChoiceSnapshot
                {
                    AchievementId = x.Id,
                    Level = level,
                    BadgeCode = x.Levels[required - 1].BadgeCode,
                    RequiredLevel = required,
                    State =
                        level == x.Levels.Length ? ResolutionChoiceState.AllLevelsCompleted
                        : running.Contains(x.Id) ? ResolutionChoiceState.InProgress
                        : ResolutionChoiceState.Available,
                };
            }),
        ];
    }

    /// <summary>
    /// Opens the progress window, counted from the achievement's start as its texts do ("enter 20
    /// rooms"): full for one that was reached. Nothing for one whose time is up; its furni says so.
    /// </summary>
    private async Task SendProgressAsync(
        TurboDbContext db,
        PlayerResolutionEntity resolution,
        CancellationToken ct
    )
    {
        var state = StateOf(resolution);

        if (state == ResolutionStates.FAILED || TargetOf(resolution) is not { } target)
            return;

        var total = target.Level.Requirement;
        var value = (await ProgressOfAsync(db, resolution, ct))?.Value ?? 0;

        await _grainFactory.SendComposerToPlayerAsync(
            _state.PlayerId,
            new AchievementResolutionProgressMessageComposer
            {
                ObjectId = resolution.ItemEntityId,
                AchievementId = resolution.AchievementId,
                BadgeCode = resolution.BadgeCode,
                Progress =
                    state == ResolutionStates.ACHIEVED
                        ? total
                        : (int)Math.Clamp(value / target.Definition.UnitDivisor, 0, total),
                Total = total,
                SecondsLeft = SecondsUntil(resolution.EndsAt),
            },
            ct
        );
    }

    /// <summary>Tells a furni what its resolution, or having none, makes of it.</summary>
    private async Task ShowAsync(
        RoomId roomId,
        RoomObjectId itemId,
        PlayerResolutionEntity? resolution,
        CancellationToken ct
    )
    {
        var state = StateOf(resolution);

        if (resolution?.ReachedAt is { } reachedAt)
        {
            var player = await _grainFactory
                .GetPlayerGrain(PlayerId.Parse(resolution.PlayerEntityId))
                .GetSummaryAsync(ct);

            Show(
                roomId,
                itemId,
                new()
                {
                    State = state,
                    BadgeCode = resolution.BadgeCode,
                    PlayerName = player.Name,
                    Date = reachedAt.ToString(TrophyData.DATE_FORMAT, CultureInfo.InvariantCulture),
                }
            );

            return;
        }

        Show(
            roomId,
            itemId,
            new()
            {
                State = state,
                EndsAtUtc =
                    state == ResolutionStates.IN_PROGRESS
                        ? DateTime.SpecifyKind(resolution!.EndsAt, DateTimeKind.Utc)
                        : null,
            }
        );
    }

    /// <summary>Told, not awaited: the room answers in its own turn.</summary>
    private void Show(RoomId roomId, RoomObjectId itemId, ShowResolutionInteraction interaction) =>
        _grainFactory
            .GetRoomGrain(roomId)
            .InteractWithItemRemotelyAsync(itemId, interaction, CancellationToken.None)
            .LogAndForget(
                _logger,
                "tell resolution furni {ItemId} in room {RoomId} of player {PlayerId} its state",
                itemId,
                roomId,
                _state.PlayerId
            );
}
