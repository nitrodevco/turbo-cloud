using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Events.Bot;
using Turbo.Primitives.Rooms.Events.Player;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;
using Turbo.Primitives.Rooms.Wired;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Triggers;

/// <summary>
/// Fires when a player enters, or a bot is placed (<see cref="BotPlacedEvent"/>), whoever it is.
/// Habbo's editor for it has no inputs (habbo-js triggerconfs <c>AvatarEntersRoom</c>), so it
/// stores no text: the name a Morningstar room's box carried is dropped as the box loads.
/// </summary>
[RoomObjectLogic("wf_trg_enter_room")]
public class WiredTriggerHabboJoinRoom(
    IStuffDataFactory stuffDataFactory,
    IRoomFloorItemContext ctx
) : FurnitureWiredTriggerLogic(stuffDataFactory, ctx)
{
    public override int WiredCode => (int)WiredTriggerType.AVATAR_ENTERS_ROOM;
    public override List<Type> SupportedEventTypes { get; } =
    [typeof(PlayerEnterEvent), typeof(BotPlacedEvent)];

    protected override int GetStringParamMaxLength() => 0;

    public override Task<bool> CanTriggerAsync(IWiredProcessingContext ctx, CancellationToken ct) =>
        Task.FromResult(ctx.Event is PlayerEnterEvent or BotPlacedEvent);
}
