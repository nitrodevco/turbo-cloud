using System;
using System.Collections.Generic;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Snapshots.Avatars;

namespace Turbo.Primitives.Rooms.Object.Avatars;

/// <summary>
/// A user, pet or bot in a room. It has no logic of its own as a furni has: what avatars do is the
/// room's modules' and tick systems', and a furni somebody walks on is handed the avatar itself.
/// </summary>
public interface IRoomAvatar : IRoomObject
{
    public RoomObjectType AvatarType { get; }
    public string Name { get; }
    public string Motto { get; }
    public string Figure { get; }
    public Rotation HeadRotation { get; }
    public int JumpPower { get; }
    public Dictionary<AvatarStatusType, string> Statuses { get; }

    public Altitude PostureOffset { get; set; }
    public int GoalTileId { get; }
    public int NextTileId { get; set; }
    public bool IsWalking { get; set; }

    /// <summary>
    /// Inside a teleporter's sequence: the player's own walk requests are refused until it lets
    /// them out, but the teleporter's walks (in and out of it) still go through.
    /// </summary>
    public bool IsTeleporting { get; set; }
    public bool NeedsInvoke { get; set; }

    /// <summary>
    /// The tiles still ahead on the walk, in reverse: the goal first and the next step last, so
    /// taking a step removes the last entry instead of shifting the whole list.
    /// </summary>
    public List<int> TilePath { get; }

    public long NextMoveStepAtMs { get; set; }
    public long NextMoveUpdateAtMs { get; set; }
    public long PendingStopAtMs { get; set; }

    /// <summary>
    /// When a head turned toward someone talking looks back to the body, 0 for none.
    /// </summary>
    public long HeadRevertAtMs { get; set; }

    /// <summary>The hand item (drink, snack) the avatar carries, 0 for none.</summary>
    public int HandItemId { get; }

    /// <summary>When the sip it was told to take of the hand item ends (room clock), 0 for none.</summary>
    public long HandItemUseEndsAtMs { get; set; }

    /// <summary>
    /// The dance the avatar is doing, none for standing still. Every avatar carries one because
    /// wired reads and writes it on any of them, but only an avatar the client draws as a user
    /// shows it: <c>RoomObjectUserTypes.getVisualizationType</c> maps a bot to <c>"user"</c>,
    /// while a pet keeps its own visualization and never dances.
    /// </summary>
    public AvatarDanceType DanceType { get; }

    /// <summary>
    /// The effect the avatar is wearing, 0 for none. As with <see cref="DanceType"/> a pet holds
    /// one without showing it, because only the client's <c>AvatarLogic</c> reads the effect
    /// update and a pet is driven by <c>PetLogic</c>.
    /// </summary>
    public int EffectId { get; }

    /// <summary>
    /// What put <see cref="EffectId"/> on: <see cref="AvatarEffectSource.Kept"/> while there is none.
    /// </summary>
    public AvatarEffectSource EffectSource { get; }

    /// <summary>
    /// Whether the worn effect is shown over a wired one, as what water, a trap, a freeze and a
    /// teleport put on is.
    /// </summary>
    public bool EffectCoversWired { get; }

    /// <summary>
    /// The effect the avatar goes back to when a trap, a freeze or a teleport takes its own off: the
    /// last <see cref="AvatarEffectSource.Kept"/> one, 0 for none.
    /// </summary>
    public int KeptEffectId { get; }

    /// <summary>
    /// When the worn effect ends by itself (room clock) and the kept one comes back, 0 for never.
    /// Whatever is put on meanwhile stays on.
    /// </summary>
    public long EffectEndsAtMs { get; }

    /// <summary>
    /// The effect wired put over the avatar (<c>@wired_effect</c>, "Give User Effect"), 0 for
    /// none. It is kept on the avatar only, so it is gone when the avatar leaves, and it covers
    /// <see cref="EffectId"/> without replacing it: taking it off shows the worn effect again.
    /// </summary>
    public int WiredEffectId { get; }

    /// <summary>
    /// The effect the room is shown: the wired one while there is one, unless the worn one covers
    /// it (<see cref="EffectCoversWired"/>), else the worn one.
    /// </summary>
    public int ShownEffectId { get; }

    /// <summary>Milliseconds (room clock) of the avatar's last deliberate action.</summary>
    public long LastActiveAtMs { get; }
    public bool IsIdle { get; }

    /// <summary>
    /// The avatar's last expression (wave, blow kiss, laugh...) and when, on the room clock, it
    /// was made; <see cref="AvatarExpressionType.None"/> before the first.
    /// </summary>
    public AvatarExpressionType Expression { get; }
    public long ExpressionAtMs { get; }

    /// <summary>Frozen avatars cannot walk. Whatever freezes one also thaws it.</summary>
    public bool IsFrozen { get; }

    /// <summary>Whether being teleported thaws a frozen avatar. Set with the freeze and gone with it.</summary>
    public bool ThawsOnTeleport { get; }

    /// <summary>
    /// Until when (room clock) a trap keeps the avatar from walking. It is apart from
    /// <see cref="IsFrozen"/>: thawing frees nobody from a trap, a trap thaws nobody, and
    /// <c>@is_frozen</c> does not count it (official client capture 2026-12-24).
    /// </summary>
    public long HeldUntilMs { get; set; }

    /// <summary>
    /// When the slide a wired move gave the avatar ends (room clock), 0 for none. Until then its
    /// UserUpdates carry <c>wf</c>, which tells the client to let the slide run instead of
    /// putting the avatar down where the update says (AS3 UserUpdateMessageParser "wf" ->
    /// skipPositionUpdate, MovingObjectLogic.processUpdateMessage).
    /// </summary>
    public long WiredMoveEndsAtMs { get; }

    /// <summary>Starts a wired slide that ends at <paramref name="endsAtMs"/>.</summary>
    public void BeginWiredMove(long endsAtMs);

    /// <summary>Ends a wired slide; the next UserUpdate goes without <c>wf</c>.</summary>
    public void EndWiredMove();
    public void SetGoalTileId(int tileId);

    /// <summary>Spends one of the current walk's re-routes round a blocked step; false once they are used up.</summary>
    public bool TryRerouteGoal();
    public bool SetHandItem(int handItemId);

    /// <summary>
    /// Starts or stops a dance. False when it changes nothing, and when the avatar is sitting or
    /// lying: it cannot dance down there, though it can always stop.
    /// </summary>
    public bool SetDance(AvatarDanceType danceType = AvatarDanceType.None);

    /// <summary>
    /// Puts an effect on the avatar, 0 to take it off. False when it changes nothing. One that
    /// ends by itself does at <paramref name="endsAtMs"/> (<see cref="EffectEndsAtMs"/>).
    /// </summary>
    public bool SetEffect(
        int effectId = 0,
        AvatarEffectSource source = AvatarEffectSource.Kept,
        long endsAtMs = 0
    );

    /// <summary>
    /// Takes the kept effect off from under the one the avatar wears for something else
    /// (<see cref="KeptEffectId"/>): it is not what they go back to any more.
    /// </summary>
    public void ForgetKeptEffect();

    /// <summary>Puts a wired effect over the avatar, 0 to take it off. False when it changes nothing.</summary>
    public bool SetWiredEffect(int effectId = 0);
    public void Touch(long nowMs);
    public void SetIdle(bool isIdle);
    public void SetExpression(AvatarExpressionType expression, long atMs);
    public void SetFrozen(bool isFrozen, bool thawsOnTeleport = false);
    public void SetBodyRotation(Rotation rot);
    public void SetHeadRotation(Rotation rot);

    /// <summary>
    /// Sits down, or stands up with <paramref name="flag"/> false. <paramref name="canStandUp"/>
    /// is false on a seat, which holds the sitter: the client then offers no Stand.
    /// </summary>
    public void Sit(
        bool flag = true,
        Altitude? height = null,
        Rotation? rot = null,
        bool canStandUp = true
    );
    public void Lay(bool flag = true, Altitude? height = null, Rotation? rot = null);

    public void AddStatus(AvatarStatusType type, string value);
    public bool HasStatus(params ReadOnlySpan<AvatarStatusType> types);
    public void RemoveStatus(params ReadOnlySpan<AvatarStatusType> types);

    /// <summary>
    /// The avatar as it is now, made anew each time: no copy is kept that a change could leave
    /// behind. Reading it tells no one anything: an avatar that changed stays
    /// <see cref="IRoomObject.IsDirty"/> until <see cref="TakeUpdate"/>.
    /// </summary>
    public RoomAvatarSnapshot GetSnapshot();

    /// <summary>
    /// The avatar for a <c>UserUpdate</c> that goes to everyone in the room, who then have been
    /// told of every change so far: the avatar tick sends it again only once it changes again.
    /// A <c>Users</c> is no such update, as it carries no status and no head direction.
    /// </summary>
    public RoomAvatarSnapshot TakeUpdate();
}
