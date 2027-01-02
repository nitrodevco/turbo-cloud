using System;
using System.Collections.Generic;
using System.Text;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Object.Avatars;
using Turbo.Primitives.Rooms.Snapshots.Avatars;

namespace Turbo.Rooms.Object.Avatars;

public abstract class RoomAvatar : RoomObject, IRoomAvatar
{
    public abstract RoomObjectType AvatarType { get; }

    public string Name { get; protected set; } = string.Empty;
    public string Motto { get; protected set; } = string.Empty;
    public string Figure { get; protected set; } = string.Empty;

    public Rotation HeadRotation { get; protected set; }
    public int JumpPower { get; protected set; }
    public Dictionary<AvatarStatusType, string> Statuses { get; } = [];

    public Altitude PostureOffset { get; set; } = Altitude.Zero;
    public int GoalTileId { get; private set; } = -1;
    public int NextTileId { get; set; } = -1;
    public bool IsWalking { get; set; } = false;
    public bool IsTeleporting { get; set; } = false;
    public bool NeedsInvoke { get; set; } = false;
    public List<int> TilePath { get; } = [];

    public long NextMoveStepAtMs { get; set; } = 0;
    public long NextMoveUpdateAtMs { get; set; } = 0;
    public long PendingStopAtMs { get; set; } = 0;
    public long HeadRevertAtMs { get; set; } = 0;
    public int HandItemId { get; private set; } = 0;
    public long HandItemUseEndsAtMs { get; set; } = 0;
    public AvatarDanceType DanceType { get; private set; } = AvatarDanceType.None;
    public int EffectId { get; private set; } = 0;
    public AvatarEffectSource EffectSource { get; private set; } = AvatarEffectSource.Kept;

    public bool EffectCoversWired =>
        EffectSource
            is AvatarEffectSource.Water
                or AvatarEffectSource.Trap
                or AvatarEffectSource.Freeze
                or AvatarEffectSource.Teleport;

    public int KeptEffectId { get; private set; } = 0;
    public long EffectEndsAtMs { get; private set; } = 0;
    public int WiredEffectId { get; private set; } = 0;
    public int ShownEffectId => WiredEffectId != 0 && !EffectCoversWired ? WiredEffectId : EffectId;
    public long LastActiveAtMs { get; private set; } = 0;
    public bool IsIdle { get; private set; } = false;
    public AvatarExpressionType Expression { get; private set; } = AvatarExpressionType.None;
    public long ExpressionAtMs { get; private set; } = 0;
    public bool IsFrozen { get; private set; } = false;
    public bool ThawsOnTeleport { get; private set; } = false;
    public long HeldUntilMs { get; set; } = 0;
    public long WiredMoveEndsAtMs { get; private set; } = 0;

    private int _goalTries = 0;

    /// <summary>How many times one walk may find a new way round a step blocked on the way.</summary>
    private const int MAX_GOAL_REROUTES = 3;

    /// <summary>
    /// Sets the goal of a new walk, or clears it with -1, and starts its re-route count over.
    /// Every walk request starts here: a click on a tile the avatar walked to, or was refused,
    /// a moment ago is a new walk, not a re-route of the old one.
    /// </summary>
    public void SetGoalTileId(int tileId)
    {
        GoalTileId = tileId;
        _goalTries = 0;
    }

    /// <summary>Spends one of the current walk's re-routes; false once they are used up.</summary>
    public bool TryRerouteGoal() => GoalTileId >= 0 && ++_goalTries < MAX_GOAL_REROUTES;

    /// <summary>
    /// Turns the whole avatar: the head follows the body. This is an override and not a second
    /// method, because an avatar reached through <see cref="IRoomObject"/> must turn the same way
    /// as one reached through its own type; while it was hidden with <c>new</c>, a walking avatar
    /// turned its body and left its head where it was.
    /// </summary>
    public override void SetRotation(Rotation rot)
    {
        SetBodyRotation(rot);
        SetHeadRotation(rot);
    }

    /// <summary>Turns the body and leaves the head where it is (a look-at, a pet glancing round).</summary>
    public void SetBodyRotation(Rotation rot) => base.SetRotation(rot);

    public void SetHeadRotation(Rotation rot)
    {
        if (HeadRotation == rot)
            return;

        HeadRotation = rot;

        MarkDirty();
    }

    /// <summary>
    /// Sits the avatar down, or stands it up with <paramref name="flag"/> false. The status
    /// carries the height and whether the sitter may stand up where it is, as Habbo writes it:
    /// <c>sit 0.55 1</c> on the floor, <c>sit 0.55 0</c> on a seat (official captures
    /// <c>/wf/sit 0.55 0/</c> and <c>/sit 1.2 0/</c> on seats). The client reads the last as
    /// <c>canStandUp</c>: it shows the own avatar menu's Stand button (Flash
    /// <c>OwnAvatarMenuView.as:205</c>), and build 116 lets only a floor sitter be dragged round.
    /// </summary>
    public virtual void Sit(
        bool flag = true,
        Altitude? height = null,
        Rotation? rot = null,
        bool canStandUp = true
    )
    {
        var finalHeight = height ?? Altitude.FromValue(0.5);

        if (flag)
        {
            RemoveStatus(AvatarStatusType.Lay);

            // Nothing dances sitting down. Every kind of avatar did this in its own override
            // before; the posture is the base's to keep, so the dance it cancels is too.
            SetDance(AvatarDanceType.None);

            rot ??= Rotation;

            SetRotation(rot.Value.ToSitRotation());
            AddStatus(
                AvatarStatusType.Sit,
                $"{finalHeight.ToStatusString()} {(canStandUp ? 1 : 0)}"
            );
        }
        else
        {
            if (!HasStatus(AvatarStatusType.Sit))
                return;

            RemoveStatus(AvatarStatusType.Sit);
        }
    }

    public virtual void Lay(bool flag = true, Altitude? height = null, Rotation? rot = null)
    {
        var finalHeight = height ?? Altitude.FromValue(0.5);

        if (flag)
        {
            RemoveStatus(AvatarStatusType.Sit);

            SetDance(AvatarDanceType.None);

            rot ??= Rotation;

            SetRotation(rot.Value.ToSitRotation());
            AddStatus(AvatarStatusType.Lay, finalHeight.ToStatusString());
        }
        else
        {
            if (!HasStatus(AvatarStatusType.Lay))
                return;

            RemoveStatus(AvatarStatusType.Lay);
        }
    }

    public bool SetHandItem(int handItemId)
    {
        if (handItemId < 0 || handItemId == HandItemId)
            return false;

        HandItemId = handItemId;
        HandItemUseEndsAtMs = 0;

        if (handItemId == 0)
            RemoveStatus(AvatarStatusType.CarryItem);
        else
            AddStatus(AvatarStatusType.CarryItem, handItemId.ToString());

        return true;
    }

    /// <summary>
    /// Every avatar dances the same way, so this lives here rather than once per kind. Stopping
    /// is always allowed; only starting is refused to an avatar that is sitting or lying. It
    /// leaves the avatar clean, as everything the caller tells the room in a packet of its own
    /// does (an effect, sleep, a look, a worn group): marked dirty, the avatar tick would say it
    /// a second time.
    /// </summary>
    public bool SetDance(AvatarDanceType danceType = AvatarDanceType.None)
    {
        if (DanceType == danceType)
            return false;

        if (
            danceType != AvatarDanceType.None
            && HasStatus(AvatarStatusType.Sit, AvatarStatusType.Lay)
        )
            return false;

        DanceType = danceType;

        return true;
    }

    public bool SetEffect(
        int effectId = 0,
        AvatarEffectSource source = AvatarEffectSource.Kept,
        long endsAtMs = 0
    )
    {
        if (effectId < 0)
            return false;

        if (effectId == 0)
            source = AvatarEffectSource.Kept;

        if (source == AvatarEffectSource.Kept)
            KeptEffectId = effectId;

        EffectEndsAtMs = endsAtMs;

        if (EffectId == effectId && EffectSource == source)
            return false;

        EffectId = effectId;
        EffectSource = source;

        return true;
    }

    public void ForgetKeptEffect() => KeptEffectId = 0;

    public bool SetWiredEffect(int effectId = 0)
    {
        if (effectId < 0 || WiredEffectId == effectId)
            return false;

        WiredEffectId = effectId;

        return true;
    }

    public void Touch(long nowMs) => LastActiveAtMs = nowMs;

    public void SetIdle(bool isIdle) => IsIdle = isIdle;

    public void SetExpression(AvatarExpressionType expression, long atMs)
    {
        Expression = expression;
        ExpressionAtMs = atMs;
    }

    public void BeginWiredMove(long endsAtMs)
    {
        WiredMoveEndsAtMs = Math.Max(endsAtMs, 1);

        MarkDirty();
    }

    /// <summary>
    /// Said once more without the <c>wf</c>: official sends the next UserUpdate of a user it no
    /// longer slides even with nothing else changed (2026-10-17T18-25-30, "/wf/sit 0.55 0/" then
    /// "/sit 0.55 0/" on the same tile a second after its last move).
    /// </summary>
    public void EndWiredMove()
    {
        if (WiredMoveEndsAtMs == 0)
            return;

        WiredMoveEndsAtMs = 0;

        MarkDirty();
    }

    public void SetFrozen(bool isFrozen, bool thawsOnTeleport = false)
    {
        IsFrozen = isFrozen;
        ThawsOnTeleport = isFrozen && thawsOnTeleport;
    }

    /// <summary>
    /// The statuses as the client's <c>Users</c> and <c>UserUpdate</c> packets carry them:
    /// <c>/key value/key value/</c>. Every kind of avatar writes its snapshot with this.
    /// </summary>
    protected string BuildStatusString()
    {
        var status = new StringBuilder("/");

        // A key alone, first: "/wf/sit 0.55 0/" (official client capture 2026-10-17T18-25-30,
        // every UserUpdate in the half second after a wired move, 16/16).
        if (WiredMoveEndsAtMs > 0)
            status.Append("wf/");

        foreach (var (type, value) in Statuses)
            status.Append(type.ToLegacyString()).Append(' ').Append(value).Append('/');

        return status.ToString();
    }

    public void AddStatus(AvatarStatusType type, string value)
    {
        Statuses[type] = value;

        MarkDirty();
    }

    // Spans, not arrays: these run for every avatar on every step, and a params array was a
    // fresh allocation per call.
    public bool HasStatus(params ReadOnlySpan<AvatarStatusType> types)
    {
        foreach (var type in types)
        {
            if (Statuses.ContainsKey(type))
                return true;
        }

        return false;
    }

    public void RemoveStatus(params ReadOnlySpan<AvatarStatusType> types)
    {
        if (types.Length == 0)
            return;

        var updated = false;

        foreach (var type in types)
        {
            if (Statuses.Remove(type))
                updated = true;
        }

        if (updated)
            MarkDirty();
    }

    public abstract RoomAvatarSnapshot GetSnapshot();

    public RoomAvatarSnapshot TakeUpdate()
    {
        _dirty = false;

        return GetSnapshot();
    }
}
