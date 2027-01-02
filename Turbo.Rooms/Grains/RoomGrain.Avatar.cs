using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Turbo.Primitives.Action;
using Turbo.Primitives.Guilds;
using Turbo.Primitives.Messages.Outgoing.Users;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Orleans;
using Turbo.Primitives.Players;
using Turbo.Primitives.Players.Snapshots;
using Turbo.Primitives.Players.Snapshots.Permissions;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Events.Player;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Object.Avatars;
using Turbo.Primitives.Rooms.Snapshots;
using Turbo.Primitives.Rooms.Snapshots.Avatars;

namespace Turbo.Rooms.Grains;

public sealed partial class RoomGrain
{
    public async Task<ImmutableArray<IComposer>> CreateAvatarFromPlayerAsync(
        ActionContext ctx,
        PlayerSummarySnapshot snapshot,
        RoomEntrySnapshot entry,
        CancellationToken ct
    )
    {
        try
        {
            return await EnterAsync(ctx, snapshot, entry, ct);
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Failed to create avatar for player {PlayerId} in room {RoomId}.",
                snapshot.PlayerId,
                _state.RoomId
            );

            return [];
        }
    }

    /// <summary>
    /// Makes the player's avatar and the rest of their entry: what every way in shares, an entry
    /// through <c>IRoomService</c> and a spectator walking in from the line
    /// (<see cref="WalkInFromLineAsync"/>) alike.
    /// </summary>
    private async Task<ImmutableArray<IComposer>> EnterAsync(
        ActionContext ctx,
        PlayerSummarySnapshot snapshot,
        RoomEntrySnapshot entry,
        CancellationToken ct
    )
    {
        var avatar = await AvatarModule.CreateAvatarFromPlayerAsync(ctx, snapshot, entry, ct);

        if (snapshot.PlayerId == _state.RoomSnapshot.OwnerId)
            _state.NotesSinceOwnerLeft = 0;

        // The place the line held for them, if it did, is theirs now.
        await QueueModule.TakePlaceAsync(snapshot.PlayerId, ct);

        await PublishRoomEventAsync(
            new PlayerEnterEvent
            {
                RoomId = _state.RoomId,
                CausedBy = ctx,
                PlayerId = snapshot.PlayerId,
            },
            ct
        );

        if (avatar is not IRoomPlayer player)
            return [];

        var tail = await BuildEntryTailAsync(player, ct);

        await SendEntryStatusToOthersAsync(player, ct);

        return tail;
    }

    public Task<RoomAvatarPositionSnapshot?> GetAvatarPositionAsync(
        PlayerId playerId,
        CancellationToken ct
    ) => Task.FromResult(AvatarModule.GetPlayerPosition(playerId));

    public Task SetPlayerBadgesAsync(
        PlayerId playerId,
        ImmutableArray<PlayerBadgeSnapshot> selectedBadges,
        CancellationToken ct
    ) => AvatarModule.SetPlayerBadgesAsync(playerId, selectedBadges, ct);

    public Task SetPlayerCustomFilterWordsAsync(
        PlayerId playerId,
        List<string> words,
        CancellationToken ct
    ) => AvatarModule.SetPlayerCustomFilterWordsAsync(playerId, words, ct);

    public Task SetPlayerHabboClubAsync(
        PlayerId playerId,
        DateTime? expiresAt,
        CancellationToken ct
    ) => AvatarModule.SetPlayerHabboClubAsync(playerId, expiresAt, ct);

    public Task SetPlayerGuildMembershipsAsync(
        PlayerId playerId,
        ImmutableArray<GuildId> guildIds,
        CancellationToken ct
    ) => AvatarModule.SetPlayerGuildMembershipsAsync(playerId, guildIds, ct);

    public Task SetPlayerPermissionsAsync(
        PlayerId playerId,
        ResolvedPermissionsSnapshot permissions,
        CancellationToken ct
    ) => AvatarModule.SetPlayerPermissionsAsync(playerId, permissions, ct);

    public async Task<bool> RemoveAvatarFromPlayerAsync(
        ActionContext ctx,
        PlayerId playerId,
        CancellationToken ct
    )
    {
        try
        {
            // The trade grain calls this room back to clear the status, so it is told, never
            // awaited. A token of its own: the caller's may be cancelled once we return.
            if (TradeModule.IsTrading(playerId))
                _grainFactory
                    .GetRoomTradeGrain(_state.RoomId)
                    .CloseForPlayerAsync(playerId, CancellationToken.None)
                    .LogAndForget(
                        _logger,
                        "close the trade of player {PlayerId} leaving room {RoomId}",
                        playerId,
                        _state.RoomId
                    );

            await AvatarModule.RemoveAvatarFromPlayerAsync(ctx, playerId, ct);

            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Failed to remove avatar for player {PlayerId} in room {RoomId}.",
                playerId,
                _state.RoomId
            );

            return false;
        }
    }

    public async Task<bool> WalkAvatarToAsync(
        ActionContext ctx,
        int targetX,
        int targetY,
        CancellationToken ct
    )
    {
        try
        {
            AvatarModule.TouchAvatar(ctx.PlayerId, NowMs());

            return await AvatarModule.WalkAvatarToAsync(ctx, targetX, targetY, ct);
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Failed to walk avatar for player {PlayerId} in room {RoomId} to ({TargetX}, {TargetY}).",
                ctx.PlayerId,
                _state.RoomId,
                targetX,
                targetY
            );

            return false;
        }
    }

    public async Task<bool> UpdateAvatarWithPlayerAsync(
        PlayerSummarySnapshot snapshot,
        CancellationToken ct
    )
    {
        try
        {
            return await AvatarModule.UpdateAvatarWithPlayerAsync(snapshot, ct);
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Failed to update avatar for player {PlayerId} in room {RoomId}",
                snapshot.PlayerId,
                _state.RoomId
            );

            return false;
        }
    }

    public Task<bool> SetAvatarDanceAsync(
        ActionContext ctx,
        AvatarDanceType danceType,
        CancellationToken ct
    ) =>
        RunLoggedAsync(
            ctx,
            "dance",
            danceType,
            async () =>
                AvatarModule.TryGetPlayer(ctx.PlayerId, out var avatar)
                && await AvatarModule.SetAvatarDanceAsync(avatar.ObjectId, danceType, ct),
            Wakes.After
        );

    public Task<bool> SetAvatarEffectAsync(ActionContext ctx, int effectId, CancellationToken ct) =>
        RunLoggedAsync(ctx, "wear effect", effectId, async () =>
            AvatarModule.TryGetPlayer(ctx.PlayerId, out var avatar)
            && await AvatarModule.SetAvatarEffectAsync(avatar.ObjectId, effectId, ct)
        );

    public Task<bool> SetPlayerEffectAsync(
        ActionContext ctx,
        int effectId,
        bool isCostume,
        ImmutableArray<int> ownedEffectIds,
        CancellationToken ct
    ) =>
        RunLoggedAsync(ctx, "wear own effect", effectId, async () =>
            AvatarModule.TryGetPlayer(ctx.PlayerId, out var avatar)
            && await AvatarModule.SetPlayerEffectAsync(
                avatar.ObjectId,
                effectId,
                isCostume,
                ownedEffectIds,
                ct
            )
        );

    public Task<bool> ClearPlayerEffectIfAsync(
        ActionContext ctx,
        ImmutableArray<int> ownedEffectIds,
        CancellationToken ct
    ) =>
        RunLoggedAsync(ctx, "take own effect off", ownedEffectIds.Length, async () =>
            AvatarModule.TryGetPlayer(ctx.PlayerId, out var avatar)
            && await AvatarModule.ClearPlayerEffectIfAsync(avatar.ObjectId, ownedEffectIds, ct)
        );

    public Task<bool> SetAvatarExpressionAsync(
        ActionContext ctx,
        AvatarExpressionType expressionType,
        CancellationToken ct
    ) =>
        RunLoggedAsync(
            ctx,
            "show expression",
            expressionType,
            async () =>
                AvatarModule.TryGetPlayer(ctx.PlayerId, out var avatar)
                && await AvatarModule.SetAvatarExpressionAsync(avatar.ObjectId, expressionType, ct),
            expressionType == AvatarExpressionType.Idle ? Wakes.Never : Wakes.Before
        );

    public Task<bool> SetAvatarSignAsync(ActionContext ctx, int signType, CancellationToken ct) =>
        RunLoggedAsync(ctx, "show sign", signType, async () =>
            AvatarModule.TryGetPlayer(ctx.PlayerId, out var avatar)
            && await AvatarModule.SetAvatarSignAsync(avatar.ObjectId, signType, ct)
        );

    public Task<bool> ShowHabbiconAsync(ActionContext ctx, int habbiconId, CancellationToken ct) =>
        RunLoggedAsync(ctx, "show habbicon", habbiconId, async () =>
            AvatarModule.TryGetPlayer(ctx.PlayerId, out var avatar)
            && await AvatarModule.ShowHabbiconAsync(avatar.ObjectId, habbiconId, ct)
        );

    public Task<bool> SetAvatarPostureAsync(
        ActionContext ctx,
        AvatarPostureType postureType,
        CancellationToken ct
    ) =>
        RunLoggedAsync(ctx, "take posture", postureType, async () =>
            AvatarModule.TryGetPlayer(ctx.PlayerId, out var avatar)
            && await AvatarModule.SetAvatarPostureAsync(avatar.ObjectId, postureType, ct)
        );

    public Task<bool> PassHandItemAsync(
        ActionContext ctx,
        PlayerId targetId,
        CancellationToken ct
    ) =>
        RunLoggedAsync(ctx, "pass a hand item to player", targetId, () =>
            AvatarModule.PassHandItemAsync(ctx, targetId, ct)
        );

    public Task<bool> DropHandItemAsync(ActionContext ctx, CancellationToken ct) =>
        RunLoggedAsync(ctx, "drop", "their hand item", () =>
            AvatarModule.DropHandItemAsync(ctx, ct)
        );

    public Task<bool> UseHandItemAsync(ActionContext ctx, CancellationToken ct) =>
        RunLoggedAsync(ctx, "use", "their hand item", async () =>
            AvatarModule.TryGetPlayer(ctx.PlayerId, out var avatar)
            && await AvatarModule.UseHandItemAsync(avatar, ct)
        );

    /// <summary>
    /// A plain click on an avatar wakes the clicker. The "user clicks user" trigger is fired by
    /// the client's own report of the click (<c>WiredClickUser</c>, sent while the room has one;
    /// <see cref="WiredClickAvatarAsync"/>), not by this one.
    /// </summary>
    public Task<bool> ClickAvatarAsync(
        ActionContext ctx,
        RoomObjectId targetObjectId,
        CancellationToken ct
    )
    {
        if (
            ctx.PlayerId <= 0
            || !AvatarModule.TryGetAvatar(targetObjectId, out _)
            || !AvatarModule.TryGetPlayer(ctx.PlayerId, out _)
        )
            return Task.FromResult(false);

        AvatarModule.TouchAvatar(ctx.PlayerId, NowMs());

        return Task.FromResult(true);
    }

    public async Task<bool> RespectPlayerAsync(
        ActionContext ctx,
        PlayerId targetId,
        CancellationToken ct
    )
    {
        try
        {
            if (
                targetId <= 0
                || targetId == ctx.PlayerId
                || !AvatarModule.TryGetPlayer(targetId, out _)
                || !AvatarModule.TryGetPlayer(ctx.PlayerId, out var giver)
            )
                return false;

            AvatarModule.TouchAvatar(ctx.PlayerId, NowMs());

            var result = await Turbo
                .Primitives.Players.Grains.Respect.HumanRespectOperationGrainExtensions.GetHumanRespectOperationGrain(
                    _grainFactory,
                    Guid.NewGuid().ToString("N")
                )
                .ExecuteAsync(ctx.PlayerId, targetId, ct);
            if (!result.Accepted)
                return false;

            await SendComposerToRoomAsync(
                new RespectNotificationMessageComposer
                {
                    PlayerId = targetId,
                    RespectTotal = result.TargetRespectTotal,
                },
                ct
            );

            // The giver gives the thumbs up: the client draws the respect gesture only from the
            // expression (AS3 AvatarExpressionEnum.RESPECT, 7), the notification is the bubble.
            await AvatarModule.SetAvatarExpressionAsync(
                giver.ObjectId,
                AvatarExpressionType.Respect,
                ct
            );

            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Failed to respect player {TargetId} from {PlayerId} in room {RoomId}",
                targetId,
                ctx.PlayerId,
                _state.RoomId
            );

            return false;
        }
    }

    public Task<bool> LookToAsync(
        ActionContext ctx,
        int targetX,
        int targetY,
        CancellationToken ct
    ) => RunLoggedAsync(ctx, "look towards", (targetX, targetY), async () =>
        {
            var looked = await AvatarModule.LookToAsync(ctx, targetX, targetY, ct);

            // A tagger of a tag game tags by looking at the skater beside them.
            return await TagSystem.TagAsync(ctx, targetX, targetY, ct) || looked;
        });

    public Task<bool> TurnToAsync(
        ActionContext ctx,
        int targetX,
        int targetY,
        CancellationToken ct
    ) =>
        RunLoggedAsync(ctx, "turn towards", (targetX, targetY), () =>
            AvatarModule.TurnToAsync(ctx, targetX, targetY, ct)
        );
}
