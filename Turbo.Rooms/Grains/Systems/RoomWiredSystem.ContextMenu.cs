using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Action;
using Turbo.Primitives.Messages.Outgoing.Userdefinedroomevents;
using Turbo.Primitives.Orleans;
using Turbo.Primitives.Players;
using Turbo.Primitives.Rooms.Events.Player;
using Turbo.Primitives.Rooms.Events.RoomItem;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Object.Avatars;
using Turbo.Primitives.Rooms.Object.Furniture;
using Turbo.Primitives.Rooms.Snapshots.Wired;
using Turbo.Primitives.Rooms.Wired;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Addons;
using Turbo.Rooms.Wired;

namespace Turbo.Rooms.Grains.Systems;

/// <summary>
/// The buttons "Context Menu Item" add-ons put in the menus of users and furni (habbo-js 140). A
/// user's menu waits for the room's answer to the click (<see cref="OnAvatarClickedAsync"/>), so
/// the buttons go with it; a furni's are pushed after its click. What a viewer was sent is not
/// remembered: a press is asked everything again, against the room as it is then.
/// </summary>
public sealed partial class RoomWiredSystem
{
    private ImmutableArray<(IWiredStack Stack, WiredAddonContextMenuItem Item)> _menuItems = [];

    // When each player's latest presses came in, for WiredConfig.UiInputLimit.
    private readonly Dictionary<PlayerId, Queue<long>> _menuPresses = [];

    private bool HasUserMenuItems => _menuItems.Any(x => x.Item.IsForUsers);

    private void ListMenuItems() =>
        _menuItems = [
            .. _stacksById
                .Values.OrderBy(x => x.StackId)
                .SelectMany(stack =>
                    stack
                        .Addons.OfType<WiredAddonContextMenuItem>()
                        .Where(x => x.ButtonId.Length > 0)
                        .Select(item => (stack, item))
                ),
        ];

    /// <summary>The room's own buttons in the menu <paramref name="viewer"/> opens on a user or a furni.</summary>
    private async Task<ImmutableArray<WiredContextMenuOptionSnapshot>> BuildMenuAsync(
        IRoomPlayer viewer,
        RoomObjectId targetId,
        bool isUser,
        CancellationToken ct
    )
    {
        if (_menuItems.IsEmpty || _disabledBy.Count > 0 || IsKilled(NowMs()))
            return [];

        var options = ImmutableArray.CreateBuilder<WiredContextMenuOptionSnapshot>();

        foreach (var (stack, item) in _menuItems)
        {
            if (!IsInMenuOf(item, viewer, targetId, isUser))
                continue;

            var ctx = CreateMenuContext(stack, item, viewer, targetId, isUser, ct);

            if (!item.IsVisible(ctx))
                continue;

            options.Add(
                new WiredContextMenuOptionSnapshot
                {
                    OptionId = item.ObjectId,
                    Name = await FormatMenuTextAsync(stack, item, ctx, ct),
                    Enabled = item.IsEnabled(ctx),
                }
            );
        }

        return options.ToImmutable();
    }

    /// <summary>A button was pressed: its trigger fires when the viewer could press it now.</summary>
    public async Task SelectMenuItemAsync(
        ActionContext ctx,
        bool isUser,
        int clientTargetId,
        RoomObjectId optionId,
        CancellationToken ct
    )
    {
        if (
            !AvatarModule.TryGetPlayer(ctx.PlayerId, out var viewer)
            || !TryCountMenuPress(ctx.PlayerId)
            || _disabledBy.Count > 0
            || IsKilled(NowMs())
        )
            return;

        var targetId = RoomObjectId.Parse(
            isUser ? clientTargetId : WiredFurniIds.FromClient(FurniModule, clientTargetId)
        );
        var (stack, item) = _menuItems.FirstOrDefault(x => x.Item.ObjectId == optionId);

        if (item is null || !IsInMenuOf(item, viewer, targetId, isUser))
            return;

        var menu = CreateMenuContext(stack, item, viewer, targetId, isUser, ct);

        if (!item.IsVisible(menu) || !item.IsEnabled(menu))
            return;

        await _roomGrain.PublishRoomEventAsync(menu.Event, ct);
    }

    /// <summary>A furni was clicked: the buttons the room has for it go to who clicked.</summary>
    public async Task SendFurniMenuAsync(ActionContext ctx, IRoomItem furni, CancellationToken ct)
    {
        if (
            _menuItems.IsEmpty
            || ctx.Origin != ActionOrigin.Player
            || !AvatarModule.TryGetPlayer(ctx.PlayerId, out var viewer)
        )
            return;

        var options = await BuildMenuAsync(viewer, furni.ObjectId, isUser: false, ct);

        if (options.IsEmpty)
            return;

        await GrainFactory.SendComposerToPlayerAsync(
            viewer.PlayerId,
            new WiredFurniContextMenuMessageComposer
            {
                FurniId = WiredFurniIds.ToClient(furni),
                Options = options,
            },
            ct
        );
    }

    private bool IsInMenuOf(
        WiredAddonContextMenuItem item,
        IRoomPlayer viewer,
        RoomObjectId targetId,
        bool isUser
    ) =>
        isUser
            ? AvatarModule.TryGetAvatar(targetId, out var avatar) && item.IsFor(viewer, avatar)
            : FurniModule.TryGetItem(targetId, out var furni) && item.IsFor(furni);

    // What the press gives its trigger's stack, for the conditions and the button's text to read.
    private WiredProcessingContext CreateMenuContext(
        IWiredStack stack,
        WiredAddonContextMenuItem item,
        IRoomPlayer viewer,
        RoomObjectId targetId,
        bool isUser,
        CancellationToken ct
    )
    {
        var ctx = new WiredProcessingContext(_roomGrain)
        {
            Event = new PlayerWiredContextMenuEvent
            {
                RoomId = _roomGrain.RoomId,
                CausedBy = ActionContext.CreateForPlayer(viewer.PlayerId, _roomGrain.RoomId),
                PlayerId = viewer.PlayerId,
                ButtonId = item.ButtonId,
                IsUser = isUser,
                TargetId = targetId,
            },
            Stack = stack,
            IsDryRun = true,
            CancellationToken = ct,
        };

        SeedSelectionFromEvent(ctx, ctx.Event);

        return ctx;
    }

    private async Task<string> FormatMenuTextAsync(
        IWiredStack stack,
        WiredAddonContextMenuItem item,
        WiredProcessingContext menu,
        CancellationToken ct
    )
    {
        var text = item.ButtonText;

        if (!text.Contains("$(", StringComparison.Ordinal))
            return text;

        // Only the stack's placeholders: its other add-ons change what its effects do.
        foreach (var addon in stack.Addons.Where(x => x is IWiredTextPlaceholder))
            await addon.MutatePolicyAsync(menu, ct);

        var ctx = new WiredExecutionContext(_roomGrain)
        {
            Policy = menu.Policy,
            Selected = menu.Selected,
            EventTargets = menu.EventTargets,
            CancellationToken = ct,
        };

        return await ctx.FormatTextAsync(text, ct);
    }

    private bool TryCountMenuPress(PlayerId playerId)
    {
        if (!_menuPresses.TryGetValue(playerId, out var presses))
            _menuPresses[playerId] = presses = new Queue<long>();

        var now = NowMs();

        while (presses.TryPeek(out var first) && now - first >= WiredConfig.UiInputWindowMs)
            presses.Dequeue();

        if (presses.Count >= WiredConfig.UiInputLimit)
            return false;

        presses.Enqueue(now);

        return true;
    }
}
