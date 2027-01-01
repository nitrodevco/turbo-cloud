using System;
using System.Diagnostics.CodeAnalysis;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Orleans;
using Turbo.Primitives.Rooms;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Object.Avatars;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Snapshots;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor;

/// <summary>
/// A furni a player steps into to be sent on: a teleporter, a hopper. What they share is
/// Habbo's walk in and out, one <see cref="TeleportStates.STEP_DURATION"/> at a time, in the
/// states the client draws (<see cref="TeleportStates"/>):
/// <list type="number">
/// <item>Used from anywhere, it walks the player to the tile in front of it; used by a player
/// still standing in it, whom it could not let out, it goes straight on to what it does.</item>
/// <item>It opens (<see cref="TeleportStates.OPEN"/>) and they step in; then it does what it
/// does (<see cref="OnInsideAsync"/>).</item>
/// <item>Sending them to another room (<see cref="ForwardAsync"/>), it shuts behind them once
/// they have gone, and opens to let them back out when that room did not take them.</item>
/// <item>A player arriving from another room is placed inside it
/// (<see cref="IRoomArrivalLogic"/>); it flashes, opens and lets them walk out.</item>
/// </list>
/// One player at a time; while it holds them their own walk requests are refused
/// (<see cref="IRoomAvatar.IsTeleporting"/>). Every step re-checks that the player is still
/// where it left them, and lets go the moment they are not, or when the step itself fails.
/// </summary>
public abstract class FurnitureTransportLogic(
    IStuffDataFactory stuffDataFactory,
    IRoomFloorItemContext ctx
) : FurnitureFloorLogic(stuffDataFactory, ctx), IRoomArrivalLogic
{
    // Who is walking up to it and when it stops waiting for them; they are not held yet, so a
    // later click from someone else simply takes over.
    private RoomObjectId? _approachingId;
    private long _waitUntilMs;

    // Who it holds, from stepping in until they have walked out or left.
    private RoomObjectId? _occupantId;

    protected static int StepMs => (int)TeleportStates.STEP_DURATION.TotalMilliseconds;

    /// <summary>
    /// Where its sequence is (<see cref="TeleportStates"/>), whatever the client is shown for it
    /// (<see cref="DrawnState"/>).
    /// </summary>
    protected int Phase { get; private set; } = TeleportStates.CLOSED;

    public override FurnitureUsageType GetUsagePolicy() => FurnitureUsageType.Everybody;

    // Walkable only while it stands open for someone stepping in or out.
    public override bool CanWalk() => GetState() == TeleportStates.OPEN;

    public bool CanReceiveArrival => !IsBusy;

    protected bool IsBusy => _occupantId is not null;

    public override async Task OnAttachAsync(CancellationToken ct)
    {
        // Nobody is inside one that has just been placed or loaded.
        if (GetState() != DrawnState(TeleportStates.CLOSED))
            await SetStateAsync(DrawnState(TeleportStates.CLOSED), refresh: false);

        await base.OnAttachAsync(ct);
    }

    public override async Task OnPickupAsync(ActionContext ctx, CancellationToken ct)
    {
        TimerSystem.Cancel(_ctx.ObjectId);
        _approachingId = null;

        Release();

        await base.OnPickupAsync(ctx, ct);
    }

    public override async Task OnUseAsync(ActionContext ctx, int param, CancellationToken ct)
    {
        if (FreeFor(ctx) is not { } avatar)
            return;

        // Already in it, let go there because the tile in front was taken when it opened: it
        // takes them from where they stand, whatever is in front, with no door to walk in by.
        if (IsInside(avatar))
        {
            if (!avatar.IsWalking)
                await RunStepAsync(
                    token =>
                    {
                        Hold(avatar);

                        return OnInsideAsync(avatar, token);
                    },
                    ct
                );

            return;
        }

        if (!TryGetFrontIdx(out var frontIdx))
            return;

        var map = MapModule;
        var avatarIdx = map.ToIdx(avatar.X, avatar.Y);

        if (avatarIdx == frontIdx && !avatar.IsWalking)
        {
            await RunStepAsync(token => StepInAsync(avatar, token), ct);

            return;
        }

        var (frontX, frontY) = map.GetTileXY(frontIdx);

        if (!await AvatarModule.WalkAvatarToAsync(avatar, frontX, frontY, ct))
            return;

        _approachingId = avatar.ObjectId;
        _waitUntilMs = NowMs() + RoomConfig.TeleportWalkTimeoutMs;

        Schedule(RoomConfig.AvatarTickMs, WaitForApproachAsync);
    }

    public virtual Task ReceiveArrivalAsync(IRoomAvatar avatar, CancellationToken ct) =>
        RunStepAsync(
            async _ =>
            {
                Hold(avatar);

                await ShowAsync(TeleportStates.ACTIVE);

                Schedule(StepMs, OpenToLetOutAsync);
            },
            ct
        );

    /// <summary>
    /// The acting player's avatar when it may take them now: it holds nobody and they are in no
    /// other furni. Null otherwise, and the use does nothing.
    /// </summary>
    protected IRoomAvatar? FreeFor(ActionContext ctx) =>
        !IsBusy && GetAvatar(ctx) is { IsTeleporting: false } avatar ? avatar : null;

    /// <summary>
    /// The player has stepped in and stands still inside: what this furni does with them. It
    /// ends by sending them on (<see cref="ForwardAsync"/>, or a furni of its own in this room)
    /// or by letting them back out (<see cref="OpenToLetOutAsync"/>).
    /// </summary>
    protected abstract Task OnInsideAsync(IRoomAvatar avatar, CancellationToken ct);

    /// <summary>
    /// The state the client is shown for a step of the sequence. The same by default; an asset
    /// that draws fewer states shows another (<see cref="Phase"/> keeps the step).
    /// </summary>
    protected virtual int DrawnState(int phase) => phase;

    /// <summary>Moves the sequence on to <paramref name="phase"/> and shows it.</summary>
    protected Task ShowAsync(int phase)
    {
        Phase = phase;

        return SetStateAsync(DrawnState(phase));
    }

    private async Task WaitForApproachAsync(CancellationToken ct)
    {
        if (
            IsBusy
            || !TryGetAvatar(_approachingId, out var avatar)
            || !TryGetFrontIdx(out var frontIdx)
        )
        {
            _approachingId = null;

            return;
        }

        var map = MapModule;

        if (map.ToIdx(avatar.X, avatar.Y) == frontIdx && !avatar.IsWalking)
        {
            _approachingId = null;

            await StepInAsync(avatar, ct);

            return;
        }

        // Still on the way; anyone who stopped somewhere else, or took too long, changed
        // their mind.
        if (avatar.IsWalking && NowMs() < _waitUntilMs)
        {
            Schedule(RoomConfig.AvatarTickMs, WaitForApproachAsync);

            return;
        }

        _approachingId = null;
    }

    private async Task StepInAsync(IRoomAvatar avatar, CancellationToken ct)
    {
        Hold(avatar);

        await ShowAsync(TeleportStates.OPEN);

        var (x, y) = MapModule.GetTileXY(_ctx.GetTileIdx());

        if (!await AvatarModule.WalkAvatarToAsync(avatar, x, y, ct))
        {
            await CloseAndReleaseAsync();

            return;
        }

        _waitUntilMs = NowMs() + RoomConfig.TeleportWalkTimeoutMs;

        Schedule(RoomConfig.AvatarTickMs, WaitForInsideAsync);
    }

    private async Task WaitForInsideAsync(CancellationToken ct)
    {
        if (!TryGetOccupant(out var avatar))
        {
            await CloseAndReleaseAsync();

            return;
        }

        if (IsInside(avatar) && !avatar.IsWalking)
        {
            await OnInsideAsync(avatar, ct);

            return;
        }

        if (avatar.IsWalking && NowMs() < _waitUntilMs)
        {
            Schedule(RoomConfig.AvatarTickMs, WaitForInsideAsync);

            return;
        }

        await CloseAndReleaseAsync();
    }

    /// <summary>
    /// Sends the player it holds to another room, arriving the way <paramref name="entry"/>
    /// says, and shuts once they have gone; still here after
    /// <c>RoomConfig.TeleportForwardTimeoutMs</c> (that room would not take them), they are let
    /// back out.
    /// </summary>
    protected async Task ForwardAsync(
        IRoomPlayer player,
        RoomId roomId,
        RoomEntrySnapshot entry,
        CancellationToken ct
    )
    {
        if (!TryGetOccupant(out var avatar) || !IsInside(avatar))
        {
            await CloseAndReleaseAsync();

            return;
        }

        // Told, not awaited: this runs in the room turn. The presence records how they arrive,
        // which names the furni they arrive in.
        GrainFactory
            .ForwardPlayerToRoomAsync(player.PlayerId, roomId, entry, CancellationToken.None)
            .LogAndForget(
                Logger,
                "send player {PlayerId} on to room {RoomId}",
                player.PlayerId,
                roomId
            );

        _waitUntilMs = NowMs() + RoomConfig.TeleportForwardTimeoutMs;

        Schedule(StepMs, WaitForDepartureAsync);
    }

    private async Task WaitForDepartureAsync(CancellationToken ct)
    {
        // Gone to the other room: it shuts behind them.
        if (!TryGetOccupant(out _))
        {
            await CloseAndReleaseAsync();

            return;
        }

        if (NowMs() < _waitUntilMs)
        {
            Schedule(StepMs, WaitForDepartureAsync);

            return;
        }

        // Still here: the other room would not take them (banned, full). Let them back out.
        await OpenToLetOutAsync(ct);
    }

    /// <summary>Opens and, a step later, walks the player it holds out to the tile in front.</summary>
    protected async Task OpenToLetOutAsync(CancellationToken ct)
    {
        if (!TryGetOccupant(out _))
        {
            await CloseAndReleaseAsync();

            return;
        }

        await ShowAsync(TeleportStates.OPEN);

        Schedule(StepMs, WalkOutAsync);
    }

    private async Task WalkOutAsync(CancellationToken ct)
    {
        if (
            !TryGetOccupant(out var avatar)
            || !IsInside(avatar)
            || !TryGetFrontIdx(out var frontIdx)
        )
        {
            await CloseAndReleaseAsync();

            return;
        }

        var (frontX, frontY) = MapModule.GetTileXY(frontIdx);

        // Someone standing in front blocks the way; the player stays inside and may walk off, or
        // use it again from there, once they are let go.
        if (!await AvatarModule.WalkAvatarToAsync(avatar, frontX, frontY, ct))
        {
            await CloseAndReleaseAsync();

            return;
        }

        _waitUntilMs = NowMs() + RoomConfig.TeleportWalkTimeoutMs;

        Schedule(RoomConfig.AvatarTickMs, WaitForOutsideAsync);
    }

    private async Task WaitForOutsideAsync(CancellationToken ct)
    {
        if (TryGetOccupant(out var avatar) && IsInside(avatar) && NowMs() < _waitUntilMs)
        {
            Schedule(RoomConfig.AvatarTickMs, WaitForOutsideAsync);

            return;
        }

        await CloseAndReleaseAsync();
    }

    /// <summary>Lets go of whoever it holds and shuts.</summary>
    protected async Task CloseAndReleaseAsync()
    {
        Release();

        if (Phase != TeleportStates.CLOSED || GetState() != DrawnState(TeleportStates.CLOSED))
            await ShowAsync(TeleportStates.CLOSED);
    }

    /// <summary>Holds <paramref name="avatar"/>: their own walk requests are refused from now on.</summary>
    protected void Hold(IRoomAvatar avatar)
    {
        _occupantId = avatar.ObjectId;
        avatar.IsTeleporting = true;
    }

    /// <summary>Lets go of whoever it holds, who may walk again.</summary>
    protected void Release()
    {
        if (TryGetOccupant(out var avatar))
            avatar.IsTeleporting = false;

        Free();
    }

    /// <summary>
    /// Holds nobody from here on, without touching the avatar: it was handed to another furni.
    /// </summary>
    protected void Free()
    {
        _occupantId = null;

        OnFreed();
    }

    /// <summary>It holds nobody now; anything it put off until then is done here.</summary>
    protected virtual void OnFreed() { }

    protected bool TryGetOccupant([NotNullWhen(true)] out IRoomAvatar? avatar) =>
        TryGetAvatar(_occupantId, out avatar);

    private bool TryGetAvatar(RoomObjectId? objectId, [NotNullWhen(true)] out IRoomAvatar? avatar)
    {
        avatar = null;

        return objectId is { } id && AvatarModule.TryGetAvatar(id, out avatar);
    }

    protected bool IsInside(IRoomAvatar avatar) =>
        MapModule.ToIdx(avatar.X, avatar.Y) == _ctx.GetTileIdx();

    private bool TryGetFrontIdx(out int frontIdx) =>
        MapModule.TryGetTileInFront(_ctx.GetTileIdx(), _ctx.RoomObject.Rotation, out frontIdx);

    /// <summary>Runs <paramref name="step"/> after <paramref name="delayMs"/>, on the room's timers.</summary>
    protected void Schedule(int delayMs, Func<CancellationToken, Task> step) =>
        TimerSystem.Schedule(_ctx.ObjectId, delayMs, token => RunStepAsync(step, token));

    /// <summary>
    /// Runs one step of the sequence. A step that fails lets go of whoever it holds, so they may
    /// walk again and the furni takes the next player, rather than both waiting until it is
    /// picked up; the error goes on to whoever logs it (the room's timers, the use).
    /// </summary>
    private async Task RunStepAsync(Func<CancellationToken, Task> step, CancellationToken ct)
    {
        try
        {
            await step(ct);
        }
        catch
        {
            Release();

            throw;
        }
    }
}
