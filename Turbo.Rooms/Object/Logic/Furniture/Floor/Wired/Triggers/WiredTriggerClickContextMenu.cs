using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Messages.Incoming.Userdefinedroomevents;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Events;
using Turbo.Primitives.Rooms.Events.Player;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;
using Turbo.Primitives.Rooms.Snapshots.Wired.Variables;
using Turbo.Primitives.Rooms.Wired;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Addons;
using Turbo.Rooms.Wired;
using Turbo.Rooms.Wired.Rules;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Triggers;

/// <summary>
/// "User clicks context menu": a user pressed the "Context Menu Item" with this button id
/// (habbo-js 140 <c>UnknownDefaultTriggerConf_ceb21a</c>). Its param is the kind of menu (1 users,
/// 0 furni), its text the button id, empty while none is chosen. Who pressed it is the triggering
/// user; whose menu it was is the clicked user or the triggering furni.
/// </summary>
[RoomObjectLogic("wf_trg_click_context_menu")]
public class WiredTriggerClickContextMenu(
    IStuffDataFactory stuffDataFactory,
    IRoomFloorItemContext ctx
) : FurnitureWiredTriggerLogic(stuffDataFactory, ctx), IWiredUserSourceProvider
{
    private const int TYPE_FURNI = 0;
    private const int TYPE_USERS = 1;

    public override int WiredCode => (int)WiredTriggerType.CLICK_CONTEXT_MENU;

    public override List<Type> SupportedEventTypes { get; } = [typeof(PlayerWiredContextMenuEvent)];

    public override List<IWiredParamRule> GetIntParamRules() =>
        [new WiredRangeParamRule(TYPE_FURNI, TYPE_USERS, TYPE_USERS)];

    protected override int GetStringParamMaxLength() => 32;

    private bool IsForUsers => GetIntParamOrDefault(0, TYPE_USERS) == TYPE_USERS;

    public IReadOnlyList<WiredPlayerSourceType> ProvidedUserSources =>
        IsForUsers ? [WiredPlayerSourceType.ClickedUser] : [];

    private IEnumerable<WiredAddonContextMenuItem> Items =>
        FurniModule
            .Items.Select(x => x.Logic)
            .OfType<WiredAddonContextMenuItem>()
            .Where(x => x.ButtonId.Length > 0);

    public override List<WiredVariableContextSnapshot> GetWiredContextSnapshots() =>
        [
            new WiredContextMenuItemsContextSnapshot
            {
                ContextType = WiredContextType.ContextMenuItems,
                Items =
                [
                    .. Items
                        .OrderBy(x => x.ButtonId, StringComparer.Ordinal)
                        .Select(x => (x.ObjectId.Value, x.ButtonId, x.IsForUsers)),
                ],
            },
        ];

    // The room's items come, go and are saved without this box hearing of it.
    public override Task<bool> RefreshEditorContextAsync(CancellationToken ct) =>
        Task.FromResult(true);

    public override Task<bool> ApplyWiredUpdateAsync(
        ActionContext ctx,
        UpdateWiredMessage update,
        CancellationToken ct
    )
    {
        var forUsers = update.IntParams is [TYPE_USERS, ..];

        if (
            update.StringParam is { Length: > 0 } wanted
            && !Items.Any(x => x.IsForUsers == forUsers && x.ButtonId == wanted)
        )
            throw new WiredSaveRefusedException(WiredSaveErrors.CONTEXT_MENU_INVALID_ITEM);

        return base.ApplyWiredUpdateAsync(ctx, update, ct);
    }

    public override Task<bool> MatchesEventAsync(RoomEvent evt, CancellationToken ct) =>
        Task.FromResult(
            evt is PlayerWiredContextMenuEvent pressed
                && pressed.IsUser == IsForUsers
                && pressed.ButtonId == GetStringParam()
        );

    public override Task<bool> CanTriggerAsync(IWiredProcessingContext ctx, CancellationToken ct) =>
        Task.FromResult(ctx.Event is PlayerWiredContextMenuEvent);
}
