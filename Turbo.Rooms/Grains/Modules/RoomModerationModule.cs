using System;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Turbo.Database.Context;
using Turbo.Database.Entities.Room;
using Turbo.Primitives.Action;
using Turbo.Primitives.Messages.Outgoing.Roomsettings;
using Turbo.Primitives.Moderation;
using Turbo.Primitives.Navigator.Enums;
using Turbo.Primitives.Orleans;
using Turbo.Primitives.Players;
using Turbo.Primitives.Players.Permissions;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Snapshots;

namespace Turbo.Rooms.Grains.Modules;

/// <summary>
/// Owns room-level moderation state: per-player timed mutes (persisted in room_mutes) and the
/// session-only room-wide mute toggle.
/// </summary>
public sealed class RoomModerationModule(
    RoomGrain roomGrain,
    IDbContextFactory<TurboDbContext> dbCtxFactory
) : RoomGrainComponent(roomGrain)
{
    private readonly IDbContextFactory<TurboDbContext> _dbCtxFactory = dbCtxFactory;

    // When each player was last sent this room's ban list, so a request right behind it is let go.
    private readonly System.Collections.Generic.Dictionary<PlayerId, DateTime> _banListSentAt = [];

    /// <summary>
    /// Seconds remaining on the player's personal mute, or 0 when the player is not muted.
    /// Expired entries are dropped on read.
    /// </summary>
    public int GetRemainingMuteSeconds(PlayerId playerId)
    {
        if (!State.MutedUntilByPlayerId.TryGetValue(playerId, out var mutedUntil))
            return 0;

        var remaining = mutedUntil - UtcNow.UtcDateTime;

        if (remaining <= TimeSpan.Zero)
        {
            State.MutedUntilByPlayerId.Remove(playerId);

            return 0;
        }

        return (int)Math.Ceiling(remaining.TotalSeconds);
    }

    /// <summary>
    /// True when the room-wide mute is active and the player has no rights in the room.
    /// </summary>
    public async Task<bool> IsSilencedByRoomMuteAsync(PlayerId playerId)
    {
        if (!State.IsRoomMuted)
            return false;

        var controllerLevel = await SecurityModule.GetControllerLevelAsync(playerId);

        return controllerLevel < RoomControllerType.Rights
            && !await SecurityModule.HasPermissionAsync(
                playerId,
                PermissionNodes.Room.MODERATE_ANY
            );
    }

    public async Task<bool> MutePlayerAsync(
        ActionContext ctx,
        PlayerId playerId,
        int durationMinutes,
        CancellationToken ct
    )
    {
        if (durationMinutes <= 0 || !await CanMutePlayerAsync(ctx, playerId))
            return false;

        await StoreMuteAsync(playerId, durationMinutes, ct);

        return true;
    }

    /// <summary>A mute by the room itself (wired): no actor, no rank check, the room cap still applies.</summary>
    public async Task<bool> MutePlayerBySystemAsync(
        PlayerId playerId,
        int durationMinutes,
        CancellationToken ct
    )
    {
        if (durationMinutes <= 0 || !AvatarModule.TryGetPlayer(playerId, out _))
            return false;

        var controllerLevel = await SecurityModule.GetControllerLevelAsync(playerId);

        if (controllerLevel >= RoomControllerType.Owner)
            return false;

        await StoreMuteAsync(playerId, durationMinutes, ct);

        return true;
    }

    /// <summary>Writes the mute, capped at the room's maximum, and starts applying it.</summary>
    private async Task StoreMuteAsync(PlayerId playerId, int durationMinutes, CancellationToken ct)
    {
        durationMinutes = Math.Min(durationMinutes, RoomConfig.ChatMuteMaxDurationMinutes);

        var expiresAt = UtcNow.UtcDateTime.AddMinutes(durationMinutes);

        await using var dbCtx = await _dbCtxFactory.CreateDbContextAsync(ct);

        var entity = await dbCtx.RoomMutes.FirstOrDefaultAsync(
            x => x.RoomEntityId == _roomGrain.RoomId.Value && x.PlayerEntityId == playerId.Value,
            ct
        );

        if (entity is null)
        {
            dbCtx.RoomMutes.Add(
                new RoomMuteEntity
                {
                    RoomEntityId = _roomGrain.RoomId.Value,
                    PlayerEntityId = playerId.Value,
                    DateExpires = expiresAt,
                    RoomEntity = null!,
                    PlayerEntity = null!,
                }
            );
        }
        else
        {
            entity.DateExpires = expiresAt;
        }

        await dbCtx.SaveChangesAsync(ct);

        State.MutedUntilByPlayerId[playerId] = expiresAt;
    }

    public async Task<bool> UnmutePlayerAsync(
        ActionContext ctx,
        PlayerId playerId,
        CancellationToken ct
    )
    {
        if (!await CanMutePlayerAsync(ctx, playerId))
            return false;

        await using var dbCtx = await _dbCtxFactory.CreateDbContextAsync(ct);

        await dbCtx
            .RoomMutes.Where(x =>
                x.RoomEntityId == _roomGrain.RoomId.Value && x.PlayerEntityId == playerId.Value
            )
            .ExecuteDeleteAsync(ct);

        return State.MutedUntilByPlayerId.Remove(playerId);
    }

    public async Task<bool> ToggleRoomMuteAsync(ActionContext ctx, CancellationToken ct)
    {
        var controllerLevel = await SecurityModule.GetControllerLevelAsync(ctx);

        if (controllerLevel < RoomControllerType.Owner)
            return false;

        State.IsRoomMuted = !State.IsRoomMuted;

        await _roomGrain.SendComposerToRoomAsync(
            new MuteAllInRoomEventMessageComposer { IsMuted = State.IsRoomMuted },
            ct
        );

        return true;
    }

    internal async Task EnsureMutesLoadedAsync(CancellationToken ct)
    {
        if (State.IsMutesLoaded)
            return;

        var now = UtcNow.UtcDateTime;

        await using var dbCtx = await _dbCtxFactory.CreateDbContextAsync(ct);

        var entities = await dbCtx
            .RoomMutes.AsNoTracking()
            .Where(x => x.RoomEntityId == _roomGrain.RoomId.Value && x.DateExpires > now)
            .ToListAsync(ct);

        foreach (var entity in entities)
            State.MutedUntilByPlayerId[PlayerId.Parse(entity.PlayerEntityId)] = entity.DateExpires;

        State.IsMutesLoaded = true;
    }

    public async Task<bool> KickPlayerAsync(
        ActionContext ctx,
        PlayerId playerId,
        CancellationToken ct
    )
    {
        if (!await CanModerateAsync(ctx, playerId, State.RoomSnapshot.ModSettings.WhoCanKick))
            return false;

        if (!AvatarModule.TryGetPlayer(playerId, out _))
            return false;

        await AvatarModule.RemoveAvatarFromPlayerAsync(ctx, playerId, ct);

        return true;
    }

    /// <summary>
    /// Whether a kick by the room itself leaves the player in: the owner and anyone above them.
    /// A rights holder is kicked (official client capture 2026-10-24, Kick on a rights holder).
    /// </summary>
    public async Task<bool> IsKeptFromSystemKickAsync(PlayerId playerId) =>
        await SecurityModule.GetControllerLevelAsync(playerId) >= RoomControllerType.Owner;

    /// <summary>
    /// A kick by the room itself (wired): no actor and no "who can kick" setting, but the owner
    /// and anyone above them stay, as with <see cref="MutePlayerBySystemAsync"/>. It runs inside
    /// the room tick, so the player's session is told to close without being awaited: the
    /// presence may itself be waiting on this room. The parting words, when there are any, are
    /// whispered to the player first.
    /// </summary>
    public async Task<bool> KickPlayerBySystemAsync(
        PlayerId playerId,
        string partingWords,
        CancellationToken ct
    )
    {
        if (!AvatarModule.TryGetPlayer(playerId, out var player))
            return false;

        if (await IsKeptFromSystemKickAsync(playerId))
            return false;

        if (partingWords.Length > 0)
            await ChatSystem.WhisperToPlayerAsync(player, partingWords, ct);

        await AvatarModule.RemoveAvatarFromPlayerAsync(
            ActionContext.CreateForSystem(_roomGrain.RoomId),
            playerId,
            ct
        );

        _roomGrain
            ._grainFactory.GetPlayerPresenceGrain(playerId)
            .OnRemovedFromRoomAsync(_roomGrain.RoomId, true, CancellationToken.None)
            .LogAndForget(
                Logger,
                "close the room session of player {PlayerId} kicked from room {RoomId}",
                playerId,
                _roomGrain.RoomId
            );

        return true;
    }

    /// <summary>
    /// Clears the room of everyone who is neither its owner nor allowed to moderate any room, the
    /// way a wired kick would: each is sent out by the room itself, with no "who can kick"
    /// setting in the way. <paramref name="except"/> is the one who asked, who stays whatever
    /// they hold. Returns how many left.
    /// </summary>
    public async Task<int> ClearRoomBySystemAsync(PlayerId except, CancellationToken ct)
    {
        var cleared = 0;

        foreach (var player in AvatarModule.Players.ToList())
        {
            if (
                player.PlayerId == except
                || SecurityModule.HasPermission(player, PermissionNodes.Room.MODERATE_ANY)
            )
                continue;

            if (await KickPlayerBySystemAsync(player.PlayerId, string.Empty, ct))
                cleared++;
        }

        return cleared;
    }

    /// <summary>
    /// Mutes or unmutes the whole room on the room's own authority, and tells everyone in it, as
    /// the owner's toggle does. False when the room already was as asked.
    /// </summary>
    public async Task<bool> SetRoomMutedBySystemAsync(bool muted, CancellationToken ct)
    {
        if (State.IsRoomMuted == muted)
            return false;

        State.IsRoomMuted = muted;

        await _roomGrain.SendComposerToRoomAsync(
            new MuteAllInRoomEventMessageComposer { IsMuted = muted },
            ct
        );

        return true;
    }

    /// <summary>
    /// Sends everyone out of the room, the owner and staff too, and has the room unload when its
    /// turn is over. Each session is told to leave without being awaited: the presence may itself
    /// be waiting on this room.
    /// </summary>
    public async Task EvictEveryoneAndUnloadAsync(CancellationToken ct)
    {
        foreach (var playerId in await RemoveEveryoneAndUnloadAsync(ct))
        {
            _roomGrain
                ._grainFactory.GetPlayerPresenceGrain(playerId)
                .OnRemovedFromRoomAsync(_roomGrain.RoomId, true, CancellationToken.None)
                .LogAndForget(
                    Logger,
                    "close the room session of player {PlayerId} when room {RoomId} unloads",
                    playerId,
                    _roomGrain.RoomId
                );
        }
    }

    /// <summary>
    /// Removes every avatar, the owner's and staff's too, and has the room unload when its turn
    /// is over. Returns whose avatars were removed: their sessions are still to be closed. The
    /// room's line goes first, each waiter told the room closed, so no place the avatars leave
    /// is given to it.
    /// </summary>
    public async Task<ImmutableArray<PlayerId>> RemoveEveryoneAndUnloadAsync(CancellationToken ct)
    {
        QueueModule.SendEveryoneAway();

        var playerIds = AvatarModule.Players.Select(x => x.PlayerId).ToImmutableArray();

        foreach (var playerId in playerIds)
        {
            await AvatarModule.RemoveAvatarFromPlayerAsync(
                ActionContext.CreateForSystem(_roomGrain.RoomId),
                playerId,
                ct
            );
        }

        _roomGrain.DeactivateRoom();

        return playerIds;
    }

    public async Task<bool> BanPlayerAsync(
        ActionContext ctx,
        PlayerId playerId,
        RoomBanDurationType duration,
        CancellationToken ct
    )
    {
        if (!await CanModerateAsync(ctx, playerId, State.RoomSnapshot.ModSettings.WhoCanBan))
            return false;

        var config = RoomConfig;
        var expiresAt = duration switch
        {
            RoomBanDurationType.Hour => UtcNow.UtcDateTime.AddMinutes(config.BanHourMinutes),
            RoomBanDurationType.Day => UtcNow.UtcDateTime.AddMinutes(config.BanDayMinutes),
            RoomBanDurationType.Permanent => UtcNow.UtcDateTime.AddDays(config.BanPermanentDays),
            _ => throw new ArgumentOutOfRangeException(nameof(duration), duration, null),
        };

        await using var dbCtx = await _dbCtxFactory.CreateDbContextAsync(ct);

        var entity = await dbCtx.RoomBans.FirstOrDefaultAsync(
            x => x.RoomEntityId == _roomGrain.RoomId.Value && x.PlayerEntityId == playerId.Value,
            ct
        );

        if (entity is null)
        {
            dbCtx.RoomBans.Add(
                new RoomBanEntity
                {
                    RoomEntityId = _roomGrain.RoomId.Value,
                    PlayerEntityId = playerId.Value,
                    DateExpires = expiresAt,
                    RoomEntity = null!,
                    PlayerEntity = null!,
                }
            );
        }
        else
        {
            entity.DateExpires = expiresAt;
        }

        await dbCtx.SaveChangesAsync(ct);

        State.BannedUntilByPlayerId[playerId] = expiresAt;

        if (AvatarModule.TryGetPlayer(playerId, out _))
            await AvatarModule.RemoveAvatarFromPlayerAsync(ctx, playerId, ct);

        // One who waits in the line for a place leaves it now, rather than when their turn comes.
        await QueueModule.RefuseAsync(playerId, ct);

        return true;
    }

    public async Task<bool> UnbanPlayerAsync(
        ActionContext ctx,
        PlayerId playerId,
        CancellationToken ct
    )
    {
        if (playerId <= 0 || !await CanManageBansAsync(ctx))
            return false;

        await using var dbCtx = await _dbCtxFactory.CreateDbContextAsync(ct);

        await dbCtx
            .RoomBans.Where(x =>
                x.RoomEntityId == _roomGrain.RoomId.Value && x.PlayerEntityId == playerId.Value
            )
            .ExecuteDeleteAsync(ct);

        return State.BannedUntilByPlayerId.Remove(playerId);
    }

    public async Task<ImmutableArray<RoomBannedPlayerSnapshot>?> GetBannedPlayersAsync(
        ActionContext ctx,
        CancellationToken ct
    )
    {
        if (!await CanManageBansAsync(ctx))
            return null;

        var now = UtcNow.UtcDateTime;

        // Habbo answers the first request, empty or not, and lets the client's immediate repeats go
        // unanswered (recorded on hhus, 2026-10-12: asked, answered empty, asked twice more 0.1 s
        // later, no answer). Flash asks again whenever an empty list arrives, so answering every
        // request would never end.
        if (
            _banListSentAt.TryGetValue(ctx.PlayerId, out var sentAt)
            && now - sentAt < TimeSpan.FromMilliseconds(RoomConfig.BanListRepeatIgnoreMs)
        )
            return null;

        _banListSentAt[ctx.PlayerId] = now;

        var bannedIds = _roomGrain
            ._state.BannedUntilByPlayerId.Where(x => x.Value > now)
            .Select(x => x.Key)
            .ToList();

        if (bannedIds.Count == 0)
            return [];

        var names = await _roomGrain
            ._grainFactory.GetPlayerDirectoryGrain()
            .GetPlayerNamesAsync(bannedIds, ct);

        return
        [
            .. bannedIds.Select(id => new RoomBannedPlayerSnapshot
            {
                PlayerId = id,
                Name = names.TryGetValue(id, out var name) ? name : string.Empty,
            }),
        ];
    }

    /// <summary>
    /// The ban list is part of room settings: owners, whoever the ban setting allows, and staff who
    /// moderate every room.
    /// </summary>
    private async Task<bool> CanManageBansAsync(ActionContext ctx)
    {
        var level = await SecurityModule.GetControllerLevelAsync(ctx);

        return level.IsAllowedBy(State.RoomSnapshot.ModSettings.WhoCanBan)
            || await SecurityModule.HasPermissionAsync(
                ctx.PlayerId,
                PermissionNodes.Room.MODERATE_ANY
            );
    }

    public async Task<ImmutableArray<string>?> GetRoomFilterWordsAsync(
        ActionContext ctx,
        CancellationToken ct
    )
    {
        if (!await SecurityModule.GetIsRoomOwnerAsync(ctx))
            return null;

        await EnsureFilterLoadedAsync(ct);

        return [.. State.FilterWords.Order(StringComparer.OrdinalIgnoreCase)];
    }

    public async Task<bool> UpdateRoomFilterAsync(
        ActionContext ctx,
        bool isAdding,
        string word,
        CancellationToken ct
    )
    {
        if (!await SecurityModule.GetIsRoomOwnerAsync(ctx))
            return false;

        await EnsureFilterLoadedAsync(ct);

        var config = RoomConfig;
        var words = State.FilterWords;

        word = word.Trim();

        if (
            word.Length == 0
            || word.Length
                > Math.Min(config.RoomFilterWordMaxLength, RoomFilterWordEntity.WORD_MAX_LENGTH)
            || (isAdding && !words.Contains(word) && words.Count >= config.RoomFilterMaxWords)
        )
        {
            Logger.LogWarning(
                "Rejected room filter change in room {RoomId} by player {PlayerId}: adding={IsAdding}, {Length} characters, {Count} words",
                _roomGrain.RoomId,
                ctx.PlayerId,
                isAdding,
                word.Length,
                words.Count
            );

            return false;
        }

        await using var dbCtx = await _dbCtxFactory.CreateDbContextAsync(ct);

        if (isAdding)
        {
            if (!words.Add(word))
                return true;

            dbCtx.RoomFilterWords.Add(
                new RoomFilterWordEntity
                {
                    RoomEntityId = _roomGrain.RoomId.Value,
                    Word = word,
                    RoomEntity = null!,
                }
            );

            await dbCtx.SaveChangesAsync(ct);
        }
        else
        {
            if (!words.Remove(word))
                return true;

            await dbCtx
                .RoomFilterWords.Where(x =>
                    x.RoomEntityId == _roomGrain.RoomId.Value && x.Word == word
                )
                .ExecuteDeleteAsync(ct);
        }

        return true;
    }

    /// <summary>
    /// The text with the hotel's filtered words and this room's replaced (<see cref="FilterWords"/>).
    /// </summary>
    public string ApplyFilter(string text) =>
        _roomGrain._wordFilter.Filter(text, State.FilterWords);

    internal async Task EnsureFilterLoadedAsync(CancellationToken ct)
    {
        if (State.IsFilterLoaded)
            return;

        await using var dbCtx = await _dbCtxFactory.CreateDbContextAsync(ct);

        var words = await dbCtx
            .RoomFilterWords.AsNoTracking()
            .Where(x => x.RoomEntityId == _roomGrain.RoomId.Value)
            .Select(x => x.Word)
            .ToListAsync(ct);

        State.FilterWords.UnionWith(words);
        State.IsFilterLoaded = true;
    }

    private Task<bool> CanMutePlayerAsync(ActionContext ctx, PlayerId targetId) =>
        CanModerateAsync(ctx, targetId, State.RoomSnapshot.ModSettings.WhoCanMute);

    /// <summary>
    /// Whether the actor may apply a moderation action to the target under the room's setting
    /// for it. Owners always may; nobody may act on someone of equal or higher rank.
    /// </summary>
    private async Task<bool> CanModerateAsync(
        ActionContext ctx,
        PlayerId targetId,
        ModSettingType setting
    )
    {
        if (targetId <= 0 || ctx.PlayerId == targetId)
            return false;

        // Staff who moderate every room act whatever the room's setting says, on anyone who does
        // not moderate every room too; between two of them the room levels below decide.
        if (
            await SecurityModule.HasPermissionAsync(ctx.PlayerId, PermissionNodes.Room.MODERATE_ANY)
            && !await SecurityModule.HasPermissionAsync(targetId, PermissionNodes.Room.MODERATE_ANY)
        )
            return true;

        var actorLevel = await SecurityModule.GetControllerLevelAsync(ctx);
        var targetLevel = await SecurityModule.GetControllerLevelAsync(targetId);

        if (targetLevel >= actorLevel)
            return false;

        return actorLevel.IsAllowedBy(setting);
    }
}
