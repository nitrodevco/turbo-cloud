using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Events.Player;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;
using Turbo.Primitives.Rooms.Wired;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Triggers;

/// <summary>"User Skips Camera Control": a user took their camera back with "Skip".</summary>
[RoomObjectLogic("wf_trg_cine_skip_camera")]
public class WiredTriggerSkipCamera(IStuffDataFactory stuffDataFactory, IRoomFloorItemContext ctx)
    : FurnitureWiredTriggerLogic(stuffDataFactory, ctx)
{
    public override int WiredCode => (int)WiredTriggerType.SKIP_CAMERA;

    public override List<Type> SupportedEventTypes { get; } =
    [typeof(PlayerWiredCameraSkippedEvent)];

    public override Task<bool> CanTriggerAsync(IWiredProcessingContext ctx, CancellationToken ct) =>
        Task.FromResult(ctx.Event is PlayerWiredCameraSkippedEvent);
}
