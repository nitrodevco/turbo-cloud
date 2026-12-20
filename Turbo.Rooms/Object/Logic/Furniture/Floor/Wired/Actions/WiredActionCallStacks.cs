using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Events.Wired;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;
using Turbo.Primitives.Rooms.Wired;
using Turbo.Rooms.Wired;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Actions;

/// <summary>
/// Runs the stacks the picked wired boxes belong to, handing them the current selection. The
/// target stack runs its actions "regardless of existing conditions or triggers" (official
/// furnidata 2026-10-13, id 4834); so does the negative variant, which is the caller's else
/// branch. Its own stack is never called, and a stack that already ran in the execution is
/// skipped, as on Habbo (official client capture 2026-10-24: two stacks calling each other ran
/// once each per click). A delayed call is made when its stack fires, and the called effects
/// wait out its delay (<c>RoomWiredSystem.MakeDelayedCallsAsync</c>).
///
/// With Execute In Order the called stack runs in the call's place: a stack that added 1 to a
/// global variable, called a stack that prints it and added 10 more had the called stack print 1,
/// and one whose call stood lowest had it print 0; without the add-on it printed 11 (seen on
/// Habbo 2026-12-14, qlab-ctx20 a 3 of 3, c 2 of 2, b 4 of 4).
/// </summary>
[RoomObjectLogic("wf_act_call_stacks")]
public class WiredActionCallStacks(IStuffDataFactory stuffDataFactory, IRoomFloorItemContext ctx)
    : FurnitureWiredActionLogic(stuffDataFactory, ctx)
{
    public override int WiredCode => (int)WiredActionType.CALL_ANOTHER_STACK;

    public override List<WiredFurniSourceType[]> GetAllowedFurniSources() => [WiredSources.Furni];

    public override Task<bool> ExecuteAsync(IWiredExecutionContext ctx, CancellationToken ct) =>
        CallAsync(ctx, 0, ct);

    /// <summary>
    /// Calls the picked stacks now, their effects waiting <paramref name="delayMs"/> first: a
    /// delayed call is made when its own stack fires (<c>RoomWiredSystem</c>).
    /// </summary>
    internal async Task<bool> CallAsync(
        IWiredExecutionContext ctx,
        long delayMs,
        CancellationToken ct
    )
    {
        var stackIds = new HashSet<int>();
        var ownStackId = _ctx.GetTileIdx();

        foreach (var item in GetFloorItemsAnywhere(ctx.GetSelection(this)))
        {
            var stackId = FurniModule.StackIdOf(item);

            if (stackId != ownStackId && WiredSystem.HasStack(stackId))
                stackIds.Add(stackId);
        }

        if (stackIds.Count == 0)
            return false;

        var call = new WiredStackCalledEvent
        {
            RoomId = _roomGrain.RoomId,
            CausedBy = ActionContext.CreateForWired(_roomGrain.RoomId),
            StackIds = [.. stackIds],
            FurniIds = [.. ctx.Selected.SelectedFurniIds],
            AvatarIds = [.. ctx.Selected.SelectedAvatarIds],
            Depth = ctx.Depth + 1,
            IsNegative = IsNegative,
            DelayMs = delayMs,
        };

        // The called stacks read the context this stack was started with, not what it gave
        // itself: a stack that gave a context variable 7 and called another had it print "null",
        // with Execute In Order or without and wherever the call stood (seen on Habbo 2026-12-14,
        // qlab-ctx14 cx1, qlab-ctx19 cz, qlab-ctx20, 13 of 13), while a stack started by a signal
        // whose sender gave the variable called one that printed 7 (qlab-ctx19 cy, 2 of 2).
        if (ctx is WiredContext { ContextValues.Parent: { } inherited })
            WiredSystem.CarryContextValues(call, inherited);

        // And its placeholders, as they read now (variables-info #20).
        if (ctx is WiredExecutionContext texts)
            WiredSystem.CarryPlaceholders(call, await texts.ResolvePlaceholdersToCarryAsync(ct));

        // In a stack with Execute In Order the called stacks run where the call stands, before
        // the effects above it; without one they run after the caller's effects, as a signal's
        // receivers do.
        if (ctx.Policy.ExecuteInOrder && delayMs <= 0)
            await WiredSystem.RunCalledStacksInPlaceAsync(call, ct);
        else
            await _ctx.PublishRoomEventAsync(call, ct);

        return true;
    }
}
