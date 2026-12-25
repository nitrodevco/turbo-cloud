using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture;
using Turbo.Primitives.Furniture.Interactions;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Messages.Outgoing.Room.Furniture;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Object.Avatars;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor;

/// <summary>
/// A one-way gate, as Habbo has it (official client capture 2026-10-17, a gate at direction 2):
/// only an avatar on the tile its direction points at may enter. Entering sends OneWayDoorStatus
/// 1, walks the avatar through to the tile behind, and sends 0 as it arrives there; from behind
/// nothing happens. Open or shut is only that message: the item's own data stays as it is and
/// no tile height changes, so nothing else is sent. The gate is never toggled by a plain use.
/// The other directions are derived: the entry is always the tile the direction points at.
/// <para>
/// With something on the tile behind, or no floor there at all, the avatar still enters and stands
/// in the open gate; once the way out is free they walk on with the next step. A walk of their own
/// ends the pass at any point of it: the gate sends 0 as it is ordered, before the first step. To
/// such a walk the gate is shut already, so one to the gate's own tile is refused and the pass
/// goes on, and one to the tile behind goes round (official client, live, 2026-12-25). Someone
/// standing on the tile behind is taken to hold them as a furni does (inference).
/// </para>
/// </summary>
[RoomObjectLogic("one_way_door")]
public class FurnitureOneWayDoorLogic(IStuffDataFactory stuffDataFactory, IRoomFloorItemContext ctx)
    : FurnitureFloorLogic(stuffDataFactory, ctx)
{
    public override FurnitureUsageType GetUsagePolicy() => FurnitureUsageType.Everybody;

    private RoomObjectId? _passing;

    // Whether the one passing is asking for a walk of their own, which does not go through it.
    private bool _isBarred;

    // Open to the one passing only: once they are in it nobody walks through past them, however
    // long they wait there.
    public override bool CanWalk() =>
        !_isBarred
        && _passing is { } passing
        && !State.TileAvatarStacks[_ctx.GetTileIdx()].Contains(passing);

    // It has no state for wired to change either: Toggle Furni State and Toggle To Random State
    // picking it only flashed, no ObjectDataUpdate (official client capture 2026-10-24, wired
    // matrix action.0.B2b / action.15.B2, 2/2 + 3/3).
    public override bool CanChangeState() => false;

    public override Task OnUseAsync(ActionContext ctx, int param, CancellationToken ct) =>
        Task.CompletedTask;

    public override async Task<bool> OnInteractAsync(
        ActionContext ctx,
        FurnitureInteraction interaction,
        CancellationToken ct
    )
    {
        if (interaction is not EnterOneWayDoorInteraction)
            return false;

        if (_passing is not null)
            return false;

        var avatar = GetAvatar(ctx);

        // Standing on the front tile, or on the last step of a walk there: the walk through then
        // starts from it, as the client sends this right after the walk that brought it there.
        if (avatar is null || (avatar.IsWalking && avatar.TilePath.Count > 0))
            return false;

        var map = MapModule;
        var doorIdx = _ctx.GetTileIdx();
        var rotation = _ctx.RoomObject.Rotation;

        // The entry side faces the gate's rotation; the exit is the tile directly behind it.
        if (
            !map.TryGetTileInFront(doorIdx, rotation, out var frontIdx)
            || map.TileOf(avatar) != frontIdx
        )
            return false;

        _passing = avatar.ObjectId;
        AvatarModule.GatesByPassing[avatar.ObjectId] = this;
        _ctx.RefreshTile();

        await SendStatusAsync(GateStates.OPEN);

        // Straight through, or into the gate to wait while there is no way out.
        var (goalX, goalY) = map.GetTileXY(
            TryGetExitIdx(out var exitIdx) && map.CanAvatarWalkBetween(avatar, doorIdx, exitIdx)
                ? exitIdx
                : doorIdx
        );

        // Shut again even if the avatar never steps in (its walk was taken over).
        TimerSystem.Schedule(_ctx.ObjectId, GateStates.CLOSE_DELAY, CloseAsync);

        if (!await AvatarModule.WalkAvatarToAsync(avatar, goalX, goalY, ct))
        {
            await ShutAsync();

            return false;
        }

        return true;
    }

    /// <summary>
    /// Shuts the gate to the walk the one passing is about to ask for themselves;
    /// <see cref="EndOwnWalkAsync"/> follows with how it went.
    /// </summary>
    internal void BeginOwnWalk()
    {
        _isBarred = true;
        _ctx.RefreshTile();
    }

    /// <summary>
    /// The one passing set off on a walk of their own, which ends the pass, or was refused it,
    /// which leaves the pass as it was.
    /// </summary>
    internal Task EndOwnWalkAsync(bool isWalking)
    {
        _isBarred = false;

        if (isWalking)
            return ShutAsync();

        _ctx.RefreshTile();

        return Task.CompletedTask;
    }

    public override async Task OnWalkOnAsync(IRoomAvatar avatar, CancellationToken ct)
    {
        await base.OnWalkOnAsync(avatar, ct);

        // In the gate: let out as soon as they can be, should the way out be taken, or be taken
        // while they were on this step.
        if (_passing == avatar.ObjectId)
            TimerSystem.Schedule(_ctx.ObjectId, RoomConfig.AvatarTickMs, CloseAsync);
    }

    public override async Task OnWalkOffAsync(IRoomAvatar avatar, CancellationToken ct)
    {
        await base.OnWalkOffAsync(avatar, ct);

        // Off the gate onto the tile behind: shut as the step there ends, when it arrives.
        if (_passing == avatar.ObjectId)
            TimerSystem.Schedule(_ctx.ObjectId, RoomConfig.AvatarTickMs, CloseAsync);
    }

    public override Task OnPickupAsync(ActionContext ctx, CancellationToken ct)
    {
        EndPass();

        return base.OnPickupAsync(ctx, ct);
    }

    private bool TryGetExitIdx(out int exitIdx) =>
        MapModule.TryGetTileInFront(
            _ctx.GetTileIdx(),
            _ctx.RoomObject.Rotation.Opposite(),
            out exitIdx
        );

    /// <summary>
    /// Walks the one passing on when they stand in the gate and the way out is free. A walk they
    /// are on, through the gate or one of their own, is left alone.
    /// </summary>
    private async Task LetOutAsync(RoomObjectId passing, CancellationToken ct)
    {
        var map = MapModule;
        var doorIdx = _ctx.GetTileIdx();

        if (
            !AvatarModule.TryGetAvatar(passing, out var avatar)
            || avatar.IsWalking
            || map.TileOf(avatar) != doorIdx
            || !TryGetExitIdx(out var exitIdx)
            || !map.CanAvatarWalkBetween(avatar, doorIdx, exitIdx)
        )
            return;

        var (exitX, exitY) = map.GetTileXY(exitIdx);

        await AvatarModule.WalkAvatarToAsync(avatar, exitX, exitY, ct);
    }

    private async Task CloseAsync(CancellationToken ct)
    {
        if (_passing is not { } passing)
            return;

        var tile = await _ctx.GetTileSnapshotAsync(ct);

        // Never close on top of someone still in it: they walk on once they can, and it looks
        // again a step later.
        if (tile.Flags.Has(RoomTileFlags.AvatarOccupied))
        {
            await LetOutAsync(passing, ct);

            TimerSystem.Schedule(_ctx.ObjectId, RoomConfig.AvatarTickMs, CloseAsync);

            return;
        }

        await ShutAsync();
    }

    private Task ShutAsync()
    {
        EndPass();
        _ctx.RefreshTile();

        return SendStatusAsync(GateStates.CLOSED);
    }

    private void EndPass()
    {
        TimerSystem.Cancel(_ctx.ObjectId);

        // Someone already passing the next gate is that one's by now.
        if (
            _passing is { } passing
            && AvatarModule.GatesByPassing.TryGetValue(passing, out var gate)
            && gate == this
        )
            AvatarModule.GatesByPassing.Remove(passing);

        _passing = null;
    }

    private Task SendStatusAsync(int status) =>
        _ctx.SendComposerToRoomAsync(
            new OneWayDoorStatusMessageComposer { FurniId = _ctx.ObjectId, Status = status }
        );
}
