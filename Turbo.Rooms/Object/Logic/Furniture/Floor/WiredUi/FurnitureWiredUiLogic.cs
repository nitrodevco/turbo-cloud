using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Furniture.ExtraData;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Messages.Outgoing.Userdefinedroomevents;
using Turbo.Primitives.Orleans;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Events.Wired;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Snapshots.Wired;
using Turbo.Rooms.Wired;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.WiredUi;

/// <summary>
/// A wired UI furni (<c>wf_ui_*</c>, habbo-js 140): a window a room builder writes, which the
/// "Open UI" box opens for users. It is no wired box: using it opens its own editor
/// (<c>WiredUiEditorOpen</c>), for whoever may modify the room's wired. What is open for whom is
/// <see cref="Turbo.Rooms.Grains.Systems.RoomWiredUiSystem"/>'s.
/// </summary>
public abstract class FurnitureWiredUiLogic(
    IStuffDataFactory stuffDataFactory,
    IRoomFloorItemContext ctx
) : FurnitureFloorLogic(stuffDataFactory, ctx)
{
    // Arrows and space: what the keyboard's editor starts with (UnknownClass_ece851's defaults).
    private static readonly int[] DEFAULT_KEYS = [37, 38, 39, 40, 32];

    private WiredUiSnapshot? _ui;

    public abstract WiredUiType UiType { get; }

    /// <summary>
    /// Whether there is anything to show. A cutscene nobody filled in has no choice to make and
    /// would leave its user with a window they cannot answer; the others have the client's texts.
    /// </summary>
    public bool CanShow => UiType != WiredUiType.Cutscene || Ui.Options.Length > 0;

    /// <summary>What the furni opens, as it was last saved.</summary>
    public WiredUiSnapshot Ui => _ui ??= BuildUi();

    /// <summary>Like a wired box, whatever its definition says: an editor opens on use.</summary>
    public override FurnitureUsageType GetUsagePolicy() => FurnitureUsageType.Controller;

    public override async Task OnUseAsync(ActionContext ctx, int param, CancellationToken ct)
    {
        if (ctx.PlayerId <= 0 || !await _roomGrain.CanModifyWiredAsync(ctx, ct))
            return;

        await GrainFactory.SendComposerToPlayerAsync(
            ctx.PlayerId,
            new WiredUiEditorOpenMessageComposer { FurniId = _ctx.ObjectId },
            ct
        );
    }

    /// <summary>Stores checked contents (<see cref="Turbo.Rooms.Grains.Systems.RoomWiredUiSystem"/> checks them).</summary>
    internal async Task StoreAsync(ActionContext ctx, WiredUiSnapshot ui, CancellationToken ct)
    {
        _ui = null;
        _ctx.RoomObject.ExtraData.UpdateSection(
            WiredUiData.SECTION,
            FurnitureExtraDataSections.ToNode(
                new WiredUiData
                {
                    WindowGroup = ui.WindowGroup,
                    Title = ui.Title,
                    Body = ui.Body,
                    PrimaryLabel = ui.PrimaryLabel,
                    SecondaryLabel = ui.SecondaryLabel,
                    KeyCodes = UiType == WiredUiType.Keyboard ? [.. ui.KeyCodes] : null,
                    BindWasdToArrows = ui.BindWasdToArrows,
                    RepeatWhenPressed = ui.RepeatWhenPressed,
                    WindowId = ui.WindowId,
                    Options =
                    [
                        .. ui.Options.Select(x => new WiredUiOptionData
                        {
                            OptionId = x.OptionId,
                            Text = x.Text,
                        }),
                    ],
                }
            )
        );

        await PublishChangedAsync(ctx, ct);
    }

    public override async Task OnAttachAsync(CancellationToken ct)
    {
        await base.OnAttachAsync(ct);
        await PublishChangedAsync(ActionContext.CreateForSystem(_roomGrain.RoomId), ct);
    }

    public override async Task OnDetachAsync(CancellationToken ct)
    {
        // A window open for someone stays open and can still be answered (official client capture
        // 2026-12-17).
        await base.OnDetachAsync(ct);
        await PublishChangedAsync(ActionContext.CreateForSystem(_roomGrain.RoomId), ct);
    }

    /// <summary>
    /// Emptied on pickup, as a wired box is. A cutscene placed again with the identifier it had
    /// could meet another that took it since.
    /// </summary>
    public override async Task OnPickupAsync(ActionContext ctx, CancellationToken ct)
    {
        await base.OnPickupAsync(ctx, ct);

        _ui = null;
        _ctx.RoomObject.ExtraData.DeleteSection(WiredUiData.SECTION);
    }

    // The clients are told which windows the room has, and that they are player-made, with the
    // rest of the wired environment: after the stacks were rebuilt.
    private Task PublishChangedAsync(ActionContext ctx, CancellationToken ct) =>
        _ctx.PublishRoomEventAsync(
            new RoomWiredStackChangedEvent
            {
                RoomId = _ctx.RoomId,
                CausedBy = ctx,
                StackIds = [_ctx.GetTileIdx()],
            },
            ct
        );

    private WiredUiSnapshot BuildUi()
    {
        var data = FurnitureExtraDataSections.Read<WiredUiData>(
            _ctx.RoomObject.ExtraData,
            WiredUiData.SECTION,
            Logger
        ) ?? new WiredUiData();

        return new WiredUiSnapshot
        {
            FurniId = _ctx.ObjectId,
            Type = UiType,
            WindowGroup = data.WindowGroup,
            Title = data.Title,
            Body = data.Body,
            PrimaryLabel = data.PrimaryLabel,
            // A confirmation always has its second button, named by the client until it is written.
            SecondaryLabel =
                UiType == WiredUiType.Confirmation
                    ? data.SecondaryLabel ?? string.Empty
                    : data.SecondaryLabel,
            KeyCodes =
                UiType == WiredUiType.Keyboard
                    ? [.. (IEnumerable<int>?)data.KeyCodes ?? DEFAULT_KEYS]
                    : [],
            BindWasdToArrows = data.BindWasdToArrows,
            RepeatWhenPressed = data.RepeatWhenPressed,
            WindowId = data.WindowId,
            Options =
            [
                .. data.Options.Select(x => new WiredUiOptionSnapshot
                {
                    OptionId = x.OptionId,
                    Text = x.Text,
                }),
            ],
        };
    }
}
