using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Object.Avatars;
using Turbo.Rooms.Grains.Systems;
using Turbo.Rooms.Object.Logic.Furniture.Floor;

namespace Turbo.Rooms.Grains.Modules;

/// <summary>A teleport with its effect: the walk before it, the landing and what is worn after.</summary>
public sealed partial class RoomAvatarModule
{
    /// <summary>
    /// Teleports the avatar onto a tile as Teleport To does, wearing the teleport's effect: what
    /// the box does to a user, and Freeze to one it sends off its field
    /// (<see cref="RoomFreezeSystem"/>; official client capture 2026-12-24, qlab-ctx34 g17 and g19:
    /// 4 on at once, on the exit 1.4 to 1.5 s later, the room told half a second after that, 4 off
    /// 3.4 to 3.5 s after it went on). False for an avatar already there.
    /// </summary>
    public async Task<bool> TeleportAvatarAsync(
        IRoomAvatar avatar,
        int tileIdx,
        bool fast,
        CancellationToken ct
    )
    {
        if (MapModule.ToIdx(avatar.X, avatar.Y) == tileIdx)
            return false;

        var config = WiredConfig;
        var effectId = fast ? config.TeleportFastEffectId : config.TeleportEffectId;
        var freezeEffectId = avatar.IsFrozen ? avatar.EffectId : 0;

        if (effectId > 0)
            await SetAvatarEffectAsync(avatar.ObjectId, effectId, AvatarEffectSource.Teleport, ct);

        var effectMs = fast ? config.TeleportFastEffectMs : config.TeleportEffectMs;

        // The step under way ends where it goes; the room sees the user stand at the next cycle.
        if (fast)
        {
            await StopWalkingAsync(avatar, ct);

            WiredSystem.RunAfter(config.TeleportFastDelayMs, token =>
                ArriveAsync(avatar, tileIdx, token)
            );
        }
        else
        {
            // The room is told of the user where they stand one avatar cycle before they land
            // (a sitter still sitting), and they land on the first cycle more than
            // TeleportDelayMs less a cycle after the fire: 1.5 to 2.0 s, two seconds for a fire on
            // a cycle (walk-on); the effect ends as long after landing as it does then (official
            // client capture 2026-10-16 to 2026-10-24, every Teleport To recorded: the extra
            // UserUpdate +1.0 to +1.5 s, landing 0.5 s and AvatarEffect 0 2.0 s after it; wired
            // matrix action.8.B3/B4). Work done between two cycles goes out on the second.
            var tickMs = RoomConfig.AvatarTickMs;
            var now = WiredSystem.DeferredNowMs;
            var landsAt = AvatarTickSystem.CycleAfter(now + config.TeleportDelayMs - tickMs);

            WiredSystem.RunAfter((int)(landsAt - 2 * tickMs - now), token =>
            {
                if (IsInRoom(avatar))
                    avatar.MarkDirty();

                return Task.CompletedTask;
            });
            WiredSystem.RunAfter((int)(landsAt - tickMs - now), token =>
                ArriveAsync(avatar, tileIdx, token)
            );

            effectMs = (int)(landsAt + config.TeleportEffectMs - config.TeleportDelayMs - now);
        }

        if (effectId > 0)
            WiredSystem.RunAfter(effectMs, token =>
                IsInRoom(avatar) && avatar.EffectId == effectId
                    ? EndEffectAsync(avatar, freezeEffectId, token)
                    : Task.CompletedTask
            );

        return true;
    }

    /// <summary>
    /// A user still frozen when the teleport's effect ends gets their freeze effect back (official
    /// client capture 2026-10-24, Freeze with "cancel on teleport" off then Teleport To: AvatarEffect
    /// 4 at the fire, 218 again 3.4 s later, still frozen; with it on, thawed on landing and
    /// AvatarEffect 0 at the same point, 1/1 each).
    /// </summary>
    private Task EndEffectAsync(IRoomAvatar avatar, int freezeEffectId, CancellationToken ct) =>
        avatar.IsFrozen && freezeEffectId > 0
            ? SetAvatarEffectAsync(avatar.ObjectId, freezeEffectId, AvatarEffectSource.Freeze, ct)
            : EndTeleportEffectAsync(avatar, ct);

    /// <summary>
    /// The user lands on the tile chosen when the box fired: a teleport goes past users on the
    /// tile, but not onto a tile closed or covered by a furni that cannot be stood on by then.
    /// The room hears of it as a status update.
    /// </summary>
    private async Task ArriveAsync(IRoomAvatar avatar, int tileIdx, CancellationToken ct)
    {
        if (
            !IsInRoom(avatar)
            || !MapModule.CanAvatarWalk(avatar, tileIdx, true, ignoreAvatars: true)
        )
            return;

        if (avatar.IsFrozen && avatar.ThawsOnTeleport)
            avatar.SetFrozen(false);

        await RelocateAvatarAsync(avatar, tileIdx, ct);

        // Landing ends a trap's hold, the one left as the one landed in, and neither trap's effect
        // (official client capture 2026-12-24: teleported out of a snow trap 0.1 s after it caught
        // them, the user walked 2.5 s after that; teleported onto one, 1.5 s after; 1/1 each).
        avatar.HeldUntilMs = 0;
    }

    /// <summary>
    /// What comes on when a teleport's effect goes: that of the area the avatar landed on, which
    /// waited for it, else the one it kept (official client capture 2026-12-24, Teleport To: 193
    /// from the trampoline landed on 3.3 s after the 4 went on, not on landing; 233 again for one
    /// who wore it before; 1/1 each).
    /// </summary>
    public Task EndTeleportEffectAsync(IRoomAvatar avatar, CancellationToken ct) =>
        MapModule.TryGetHighestFloorItem(MapModule.TileOf(avatar), out var item)
        && item.Logic is FurnitureEffectAreaLogic area
        && area.HasEffectFor(avatar)
            ? area.PutEffectOnAsync(avatar, ct)
            : PutKeptEffectBackAsync(avatar, ct);

    /// <summary>Whether <paramref name="avatar"/> is still the one in the room under its id.</summary>
    public bool IsInRoom(IRoomAvatar avatar) =>
        TryGetAvatar(avatar.ObjectId, out var current) && current == avatar;
}
