using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;
using Turbo.Primitives.Rooms.Wired;
using Turbo.Rooms.Wired;
using Turbo.Rooms.Wired.Rules;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Actions;

[RoomObjectLogic("wf_act_toggle_state")]
public class WiredActionToggleItemState(
    IStuffDataFactory stuffDataFactory,
    IRoomFloorItemContext ctx
) : FurnitureWiredActionLogic(stuffDataFactory, ctx)
{
    public override int WiredCode => (int)WiredActionType.TOGGLE_FURNI_STATE;

    protected override bool AllowsWallFurni => true;

    public override List<IWiredParamRule> GetIntParamRules() =>
        [
            new WiredBoolParamRule(false), // Toggle type
        ];

    public override List<WiredFurniSourceType[]> GetAllowedFurniSources() => [WiredSources.Furni];

    public override async Task<bool> ExecuteAsync(IWiredExecutionContext ctx, CancellationToken ct)
    {
        var selection = ctx.GetSelection(this);
        var reverse = GetIntParamOrDefault(0, false);
        var toggled = false;

        foreach (var furniId in selection.SelectedFurniIds)
        {
            // A signal antenna keeps its state: Habbo sent no update for one the toggle was
            // given (official client capture 2026-10-24T08-37-13, 2/2); its flash is the
            // signal's (RoomWiredSystem.FlashAntennas).
            if (
                !FurniModule.TryGetItem(furniId, out var item)
                || !item.Logic.CanWiredToggle()
                || WiredConfig.IsListedAntenna(item)
            )
                continue;

            // A counter has no next state: it is started, unless it runs (official client capture
            // 2026-12-25, qlab-ctx44: at rest, held, stopped and at 0, a Battle Banzai counter and
            // a Wired Game Counter alike).
            if (item.Logic is IWiredClock clock)
            {
                if (clock.ClockState != WiredClockState.Running)
                {
                    await clock.ControlAsync(WiredClockControlType.Start, ct);

                    toggled = true;
                }

                continue;
            }

            var state = reverse
                ? item.Logic.GetPrevToggleableState()
                : item.Logic.GetNextToggleableState();

            // A furni without states has nothing to toggle to: it is skipped, and a state that
            // cannot be set is logged there (WiredExecutionContext.ProcessItemStateUpdateAsync).
            await ctx.ProcessItemStateUpdateAsync(item, state);

            toggled = true;
        }

        // Nothing to toggle is not a success, as Toggle To Random State answers.
        return toggled;
    }
}
