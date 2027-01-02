using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Action;
using Turbo.Primitives.Guilds;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Players;
using Turbo.Primitives.Players.Snapshots;
using Turbo.Primitives.Players.Snapshots.Permissions;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Snapshots;
using Turbo.Primitives.Rooms.Snapshots.Avatars;

namespace Turbo.Primitives.Rooms.Grains;

public partial interface IRoomGrain
{
    /// <summary>
    /// Where a player's avatar is, or null when the player is not in this room. A read only: it
    /// does not count as the player's activity, so it never wakes an idle avatar.
    /// </summary>
    public Task<RoomAvatarPositionSnapshot?> GetAvatarPositionAsync(
        PlayerId playerId,
        CancellationToken ct
    );

    /// <summary>
    /// Puts the player's avatar in the room. Returns the end of their entry, for them alone and
    /// in Habbo's order, starting with their own avatar (which everyone else is sent through the
    /// room); empty when no avatar could be made. The caller sends it before anything the room
    /// says next, so the player is not told about their avatar after it has moved.
    /// </summary>
    public Task<ImmutableArray<IComposer>> CreateAvatarFromPlayerAsync(
        ActionContext ctx,
        PlayerSummarySnapshot snapshot,
        RoomEntrySnapshot entry,
        CancellationToken ct
    );
    public Task<bool> RemoveAvatarFromPlayerAsync(
        ActionContext ctx,
        PlayerId playerId,
        CancellationToken ct
    );
    public Task<bool> WalkAvatarToAsync(
        ActionContext ctx,
        int targetX,
        int targetY,
        CancellationToken ct
    );

    /// <summary>Turns the player's avatar to face a tile without walking.</summary>
    public Task<bool> LookToAsync(
        ActionContext ctx,
        int targetX,
        int targetY,
        CancellationToken ct
    );

    /// <summary>
    /// Turns the player's avatar whole, head and body, to face a tile (build 116's drag to turn).
    /// False for an avatar walking, or held by a seat or lying down.
    /// </summary>
    public Task<bool> TurnToAsync(
        ActionContext ctx,
        int targetX,
        int targetY,
        CancellationToken ct
    );

    /// <summary>Hands the carried item to an adjacent player.</summary>
    public Task<bool> PassHandItemAsync(ActionContext ctx, PlayerId targetId, CancellationToken ct);
    public Task<bool> DropHandItemAsync(ActionContext ctx, CancellationToken ct);

    /// <summary>
    /// The player takes one sip (or bite) of the hand item they carry. False when they are not
    /// here, carry nothing or carry what can only be held.
    /// </summary>
    public Task<bool> UseHandItemAsync(ActionContext ctx, CancellationToken ct);

    /// <summary>The badges a player in the room wears changed. Called by the presence, never awaited by it.</summary>
    public Task SetPlayerBadgesAsync(
        PlayerId playerId,
        ImmutableArray<PlayerBadgeSnapshot> selectedBadges,
        CancellationToken ct
    );

    /// <summary>
    /// A player in the room changed their own word filter; chat from then on is masked for them
    /// with the new list. Called by the presence, never awaited by it.
    /// </summary>
    public Task SetPlayerCustomFilterWordsAsync(
        PlayerId playerId,
        List<string> words,
        CancellationToken ct
    );

    /// <summary>
    /// A player in the room bought or extended their Habbo Club. Called by the presence, never
    /// awaited by it.
    /// </summary>
    public Task SetPlayerHabboClubAsync(
        PlayerId playerId,
        DateTime? expiresAt,
        CancellationToken ct
    );

    /// <summary>
    /// A player in the room joined or left a group; <paramref name="guildIds"/> is every group
    /// they are now a member of. Called by the player's guild grain, never awaited by it.
    /// </summary>
    public Task SetPlayerGuildMembershipsAsync(
        PlayerId playerId,
        ImmutableArray<GuildId> guildIds,
        CancellationToken ct
    );

    /// <summary>
    /// A player in the room had their permissions change. Called by the presence, never awaited by
    /// it.
    /// </summary>
    public Task SetPlayerPermissionsAsync(
        PlayerId playerId,
        ResolvedPermissionsSnapshot permissions,
        CancellationToken ct
    );

    /// <summary>A player clicked an avatar, which wakes them.</summary>
    public Task<bool> ClickAvatarAsync(
        ActionContext ctx,
        RoomObjectId targetObjectId,
        CancellationToken ct
    );

    /// <summary>Spends one of the giver's daily respects on a player in the room.</summary>
    public Task<bool> RespectPlayerAsync(
        ActionContext ctx,
        PlayerId targetId,
        CancellationToken ct
    );

    public Task<bool> UpdateAvatarWithPlayerAsync(
        PlayerSummarySnapshot snapshot,
        CancellationToken ct
    );
    public Task<bool> SetAvatarDanceAsync(
        ActionContext ctx,
        AvatarDanceType danceType,
        CancellationToken ct
    );
    public Task<bool> SetAvatarEffectAsync(ActionContext ctx, int effectId, CancellationToken ct);

    /// <summary>
    /// Puts an effect the player owns on their avatar, but only where the avatar is bare or wears
    /// another of <paramref name="ownedEffectIds"/>. An effect the hotel applied - riding, a game
    /// team, a freeze - is left alone. True when the avatar wears the effect afterwards.
    /// <paramref name="isCostume"/> is kept on the avatar (<see cref="Object.Avatars.IRoomPlayer.WearsCostume"/>).
    /// </summary>
    public Task<bool> SetPlayerEffectAsync(
        ActionContext ctx,
        int effectId,
        bool isCostume,
        ImmutableArray<int> ownedEffectIds,
        CancellationToken ct
    );

    /// <summary>
    /// Takes the player's own effect off their avatar: whichever of
    /// <paramref name="ownedEffectIds"/> it wears now. An effect the hotel applied, or one worn
    /// after the player's expired, changes nothing.
    /// </summary>
    public Task<bool> ClearPlayerEffectIfAsync(
        ActionContext ctx,
        ImmutableArray<int> ownedEffectIds,
        CancellationToken ct
    );
    public Task<bool> SetAvatarExpressionAsync(
        ActionContext ctx,
        AvatarExpressionType expressionType,
        CancellationToken ct
    );
    public Task<bool> SetAvatarSignAsync(ActionContext ctx, int signType, CancellationToken ct);

    /// <summary>
    /// Shows a Habbicon over the player's avatar to the room. Whether the player may use it is
    /// the caller's to check (<c>IPlayerHabbiconGrain.TriggerAsync</c>).
    /// </summary>
    public Task<bool> ShowHabbiconAsync(ActionContext ctx, int habbiconId, CancellationToken ct);
    public Task<bool> SetAvatarPostureAsync(
        ActionContext ctx,
        AvatarPostureType postureType,
        CancellationToken ct
    );
}
