using System;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture;
using Turbo.Primitives.Furniture.Interactions;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Messages.Outgoing.Room.Furniture;
using Turbo.Primitives.Orleans;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Object.Avatars;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Snapshots;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor;

/// <summary>
/// A hopper (the client's <c>furniture_random_teleport</c>, its "Start exploring!" menu): a
/// player steps into it as into a teleporter and is sent to a random other room where a hopper
/// of the same kind stands, arriving inside that one, which lets them out. Only a player who
/// meets its requirement may use it; anyone else's use is answered with the client's window
/// saying why (<see cref="RefusalCode"/>) and nothing else happens.
/// <para>
/// In the states the client draws (<see cref="TeleportStates"/>): it opens as they step in (the
/// HC hopper's door opens and shuts again), hops (2: the HC hopper shakes) while
/// <c>IHopperDestinationGrain</c> picks the room, and shuts once they have gone; the one they
/// arrive in hops, opens to let them out and shuts. An asset with fewer states (the costume
/// hopper: idle and lit) shows its last for any above it. Arcturus Morningstar's hoppers send
/// the same: 1 and 2 here, then 2, 1 and 0 at the other end.
/// </para>
/// <para>
/// With nowhere to go (no such room would let them in, or no answer within
/// <c>RoomConfig.TeleportForwardTimeoutMs</c>) it opens again and lets them back out. The room
/// is looked for elsewhere and the answer told back
/// (<see cref="HopperDestinationInteraction"/>), so the room's turn never waits on the query.
/// </para>
/// </summary>
public abstract class FurnitureHopperLogic(
    IStuffDataFactory stuffDataFactory,
    IRoomFloorItemContext ctx
) : FurnitureTransportLogic(stuffDataFactory, ctx)
{
    // Its searches so far, the one it waits for an answer to (0: none), and until when. An
    // answer names its search, so one that comes late for an earlier search is not taken for
    // the one under way.
    private int _searches;
    private int _awaitedSearch;
    private long _searchUntilMs;

    /// <summary>What the client is told when a player who does not meet the requirement uses it.</summary>
    protected abstract CustomUserNotificationType RefusalCode { get; }

    /// <summary>Whether this player may use it.</summary>
    protected abstract Task<bool> MeetsRequirementAsync(IRoomPlayer player, CancellationToken ct);

    // Walkable only while it stands open for someone stepping in or out, whatever its asset
    // draws for the other steps.
    public override bool CanWalk() => Phase == TeleportStates.OPEN;

    public override async Task OnUseAsync(ActionContext ctx, int param, CancellationToken ct)
    {
        // Busy, or the player is in another furni: nothing to ask about the requirement.
        if (FreeFor(ctx) is not IRoomPlayer player)
            return;

        if (!await MeetsRequirementAsync(player, ct))
        {
            await GrainFactory.SendComposerToPlayerAsync(
                player.PlayerId,
                new CustomUserNotificationMessageComposer { Code = RefusalCode },
                ct
            );

            return;
        }

        await base.OnUseAsync(ctx, param, ct);
    }

    public override Task<bool> OnInteractAsync(
        ActionContext ctx,
        FurnitureInteraction interaction,
        CancellationToken ct
    ) =>
        interaction is HopperDestinationInteraction answer
            ? Task.FromResult(TakeDestination(ctx, answer))
            : base.OnInteractAsync(ctx, interaction, ct);

    // An asset that draws fewer states shows its last for any above it.
    protected override int DrawnState(int phase) =>
        _ctx.Definition.TotalStates > 0 ? Math.Min(phase, _ctx.Definition.TotalStates - 1) : phase;

    // Inside: it hops, and asks where to.
    protected override async Task OnInsideAsync(IRoomAvatar avatar, CancellationToken ct)
    {
        await ShowAsync(TeleportStates.ACTIVE);

        if (avatar is not IRoomPlayer player)
        {
            Schedule(StepMs, OpenToLetOutAsync);

            return;
        }

        _awaitedSearch = ++_searches;
        _searchUntilMs = NowMs() + RoomConfig.TeleportForwardTimeoutMs;

        // Told, not awaited: the room must not wait on the query behind it.
        GrainFactory
            .GetHopperDestinationGrain()
            .FindDestinationAsync(
                _ctx.Definition.Id,
                _roomGrain.RoomId,
                _ctx.ObjectId,
                player.PlayerId,
                _awaitedSearch,
                CancellationToken.None
            )
            .LogAndForget(
                Logger,
                "find where hopper {ItemId} in room {RoomId} sends player {PlayerId}",
                _ctx.ObjectId,
                _roomGrain.RoomId,
                player.PlayerId
            );

        Schedule(StepMs, WaitForDestinationAsync);
    }

    protected override void OnFreed() => _awaitedSearch = 0;

    private async Task WaitForDestinationAsync(CancellationToken ct)
    {
        if (!TryGetOccupant(out var avatar) || !IsInside(avatar))
        {
            await CloseAndReleaseAsync();

            return;
        }

        if (NowMs() < _searchUntilMs)
        {
            Schedule(StepMs, WaitForDestinationAsync);

            return;
        }

        // No answer in time: it lets them back out.
        _awaitedSearch = 0;

        await OpenToLetOutAsync(ct);
    }

    /// <summary>
    /// Where it sends the player it holds, as <c>IHopperDestinationGrain</c> found it; only the
    /// hotel answers, and only the answer to the search under way, for the player it holds. A
    /// room: a step later they are forwarded to it, arriving in the hopper it names. None: it
    /// lets them back out.
    /// </summary>
    private bool TakeDestination(ActionContext ctx, HopperDestinationInteraction answer)
    {
        if (ctx.Origin != ActionOrigin.System)
            return Reject(ctx, answer, "only the hotel says where a hopper sends a player");

        if (
            _awaitedSearch == 0
            || answer.SearchId != _awaitedSearch
            || !TryGetOccupant(out var avatar)
            || !IsInside(avatar)
            || avatar is not IRoomPlayer player
            || player.PlayerId != answer.PlayerId
        )
            return false;

        _awaitedSearch = 0;

        if (answer.RoomId is not { } roomId || answer.ItemId.Value <= 0)
        {
            Schedule(StepMs, OpenToLetOutAsync);

            return true;
        }

        var entry = new RoomEntrySnapshot
        {
            Method = RoomEntryMethodType.RoomNetwork,
            TeleportId = answer.ItemId.Value,
            SourceRoomId = _roomGrain.RoomId,
        };

        Schedule(StepMs, token => ForwardAsync(player, roomId, entry, token));

        return true;
    }
}
