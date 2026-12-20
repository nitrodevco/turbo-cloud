using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture;
using Turbo.Primitives.Furniture.Interactions;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Furniture.StuffData;
using Turbo.Primitives.Messages.Outgoing.Room.Furniture;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Object.Furniture;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Furniture.Wall;
using Turbo.Primitives.Rooms.Object.Logic;
using Turbo.Primitives.Rooms.Snapshots.Furniture;
using Turbo.Rooms.Wired.Variables.Furniture.Smart;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor;

/// <summary>
/// An area hider (<c>conf_area_hide</c>, "Room Area Hider"): int data <c>[state, rootX, rootY,
/// width, length, invisibility, wallItems, invert]</c> as the client's area-hide logic reads it.
/// The client does the hiding (a hole in the floor, Flash <c>RoomEngine.updateAreaHide</c>); the
/// server keeps the settings, toggles them, announces both, and sends the areas in force to
/// whoever walks in.
/// </summary>
[RoomObjectLogic("area_hide")]
public class FurnitureAreaHideLogic : FurnitureFloorLogic, IIndexedValueLogic
{
    /// <summary>
    /// A hider that never stored its settings: off, no area, hiding wall items too. Habbo's
    /// dialog opens on a new hider with "Hide wall items" ticked (official client, 2026-12-20),
    /// and Flash's <c>AreaHideFurniWidget.open</c> ticks it only from the furni's own data.
    /// </summary>
    private static readonly int[] Defaults = [SwitchStates.OFF, 0, 0, 0, 0, 0, 1, 0];

    // Picked up: it hides nothing any more, though it is still on.
    private bool _detached;

    public FurnitureAreaHideLogic(IStuffDataFactory stuffDataFactory, IRoomFloorItemContext ctx)
        : base(stuffDataFactory, ctx)
    {
        // What it never stored is the default; what it did (a state alone, say) stays.
        if (StuffData is INumberStuffData numbers)
            numbers.Data.AddRange(Defaults.Skip(numbers.Data.Count));
    }

    protected override StuffDataType _stuffDataType => StuffDataType.NumberKey;

    /// <summary>One of the int data values (<c>~area_hide.*</c> reads them).</summary>
    public int ValueAt(int index) =>
        StuffData is INumberStuffData numbers ? numbers.ValueAt(index) : 0;

    /// <summary>
    /// "Make this furniture invisible": the hider itself goes out of sight while an Invisible
    /// Furni Controller is on, whether it is on or off.
    /// </summary>
    public bool IsInvisible => ValueAt(AreaHideValues.INVISIBILITY) == 1;

    /// <summary>Changes one int data value, as a smart variable write does, and announces it.</summary>
    public async Task SetValueAtAsync(int index, int value)
    {
        if (StuffData is not INumberStuffData numbers)
            return;

        var values = Values(numbers);

        values[index] = value;

        await ApplyAsync(values);
    }

    public override FurnitureUsageType GetUsagePolicy() => FurnitureUsageType.Controller;

    /// <summary>
    /// A state set from outside the hider's own toggle (wired's toggle and match-to-snapshot,
    /// a furni placed by wired) switches it like a click does: written as the state alone, the
    /// server hid the area while the clients went on drawing it.
    /// </summary>
    public override async Task SetStateAsync(int state, bool refresh = true)
    {
        if (StuffData is not INumberStuffData numbers)
        {
            await base.SetStateAsync(state, refresh);

            return;
        }

        var values = Values(numbers);

        values[AreaHideValues.STATE] =
            state == SwitchStates.ON ? SwitchStates.ON : SwitchStates.OFF;

        await ApplyAsync(values, refresh);
    }

    /// <summary>
    /// Placed while on (it keeps its state in the inventory): the clients are told the area and
    /// lose what it hides, as when it is switched on.
    /// </summary>
    public override async Task OnPlaceAsync(ActionContext ctx, CancellationToken ct)
    {
        await base.OnPlaceAsync(ctx, ct);

        if (GetActiveArea() is not { } area)
            return;

        // What was hidden before this hider stood here.
        _detached = true;
        var hiddenBefore = FurniModule.GetHiddenItemIds();
        _detached = false;

        await FurniModule.AnnounceHiddenItemsChangedAsync(hiddenBefore, ct);
        await _ctx.SendComposerToRoomAsync(new AreaHideMessageComposer { AreaHideData = area });
        FurniModule.RefreshAreaHiddenTiles();
    }

    public override async Task OnUseAsync(ActionContext ctx, int param, CancellationToken ct)
    {
        if (StuffData is not INumberStuffData numbers || !await HasRightsAsync(ctx))
            return;

        await SetStateAsync(
            numbers.ValueAt(AreaHideValues.STATE) == SwitchStates.ON
                ? SwitchStates.OFF
                : SwitchStates.ON
        );
    }

    /// <summary>All of its int data values, in the order the client reads them.</summary>
    private static int[] Values(INumberStuffData numbers) =>
        Enumerable.Range(0, AreaHideValues.COUNT).Select(numbers.ValueAt).ToArray();

    public override async Task<bool> OnInteractAsync(
        ActionContext ctx,
        FurnitureInteraction interaction,
        CancellationToken ct
    )
    {
        if (
            interaction is not SetAreaHideInteraction area
            || StuffData is not INumberStuffData numbers
        )
            return false;

        if (!await HasRightsAsync(ctx))
            return Reject(ctx, interaction, "no rights");

        var maxSize = RoomConfig.AreaHideMaxSize;

        // No area at all: Flash saves every change as it is made (AreaHideFurniWidget.AUTO_SAVE),
        // so Clear sends the 0x0 area RoomAreaSelectionManager.clearHighlight leaves, and an option
        // ticked before any area is chosen comes with one too.
        var noArea = area.Width == 0 && area.Length == 0;

        if (
            !noArea
            && (
                area.Width < 1
                || area.Length < 1
                || area.Width > maxSize
                || area.Length > maxSize
                || !MapModule.InBounds(area.RootX, area.RootY)
            )
        )
            return Reject(ctx, interaction, "area out of range");

        await ApplyAsync([
            numbers.ValueAt(AreaHideValues.STATE),
            noArea ? 0 : area.RootX,
            noArea ? 0 : area.RootY,
            area.Width,
            area.Length,
            area.Invisibility ? 1 : 0,
            area.WallItems ? 1 : 0,
            area.Invert ? 1 : 0,
        ]);

        return true;
    }

    /// <summary>
    /// The area this hider hides right now, or null while it is off: what a player who walks in
    /// is sent with the floor map, as Flash's <c>FloorHeightMapMessageParser</c> reads it.
    /// </summary>
    public AreaHideDataSnapshot? GetActiveArea()
    {
        var area = ToSnapshot();

        return !_detached && area is { On: true } ? area : null;
    }

    /// <summary>In a room again, it hides again.</summary>
    public override Task OnAttachAsync(CancellationToken ct)
    {
        _detached = false;

        if (GetActiveArea() is not null)
            FurniModule.RefreshAreaHiddenTiles();

        return base.OnAttachAsync(ct);
    }

    /// <summary>Picked up while on: the clients fill the hole again and see what it hid.</summary>
    public override async Task OnDetachAsync(CancellationToken ct)
    {
        await base.OnDetachAsync(ct);

        if (GetActiveArea() is not { } area)
            return;

        var hiddenBefore = FurniModule.GetHiddenItemIds();

        _detached = true;

        await FurniModule.AnnounceHiddenItemsChangedAsync(hiddenBefore, ct);
        await _ctx.SendComposerToRoomAsync(
            new AreaHideMessageComposer { AreaHideData = area with { On = false } }
        );
        FurniModule.RefreshAreaHiddenTiles();
    }

    private AreaHideDataSnapshot? ToSnapshot() =>
        StuffData is INumberStuffData numbers
            ? new AreaHideDataSnapshot
            {
                FurniId = _ctx.ObjectId,
                On = numbers.ValueAt(AreaHideValues.STATE) == SwitchStates.ON,
                RootX = numbers.ValueAt(AreaHideValues.ROOT_X),
                RootY = numbers.ValueAt(AreaHideValues.ROOT_Y),
                Width = numbers.ValueAt(AreaHideValues.WIDTH),
                Length = numbers.ValueAt(AreaHideValues.LENGTH),
                Invert = numbers.ValueAt(AreaHideValues.INVERT) == 1,
            }
            : null;

    /// <summary>
    /// Whether this hider, switched on, hides the item: a floor item standing in its area, a wall
    /// item there when it hides wall items, or with "invert" whatever stands outside it. The hider
    /// itself always shows, or nobody could switch it off again. An item's own tile decides, not
    /// its whole footprint (inference: the client's area is a set of floor tiles).
    /// </summary>
    public bool Hides(IRoomItem item)
    {
        if (item.ObjectId == _ctx.ObjectId)
            return false;

        if (item is IRoomWallItem && ValueAt(AreaHideValues.WALL_ITEMS) != 1)
            return false;

        return HidesTile(item.X, item.Y);
    }

    /// <summary>Whether this hider, switched on, takes the tile out of the floor.</summary>
    public bool HidesTile(int x, int y)
    {
        if (GetActiveArea() is not { } area)
            return false;

        var inside =
            x >= area.RootX
            && x < area.RootX + area.Width
            && y >= area.RootY
            && y < area.RootY + area.Length;

        return inside != area.Invert;
    }

    /// <summary>
    /// Stores new settings and tells the room as Habbo does (official client capture 2026-10-22):
    /// the new data, then the furni it now hides or shows again, then the area when the area in
    /// force changed; the tiles' heights follow with the next flush. Settings saved while it is
    /// off, or that leave its area as it was, are the data alone.
    /// </summary>
    private async Task ApplyAsync(int[] values, bool refresh = true)
    {
        var hiddenBefore = FurniModule.GetHiddenItemIds();
        var areaBefore = GetActiveArea();

        await SetNumberDataAsync(values, refresh);

        await FurniModule.AnnounceHiddenItemsChangedAsync(hiddenBefore, CancellationToken.None);

        var areaNow = GetActiveArea();

        if (areaNow != areaBefore)
            await _ctx.SendComposerToRoomAsync(
                new AreaHideMessageComposer
                {
                    AreaHideData = areaNow ?? areaBefore! with { On = false },
                }
            );

        FurniModule.RefreshAreaHiddenTiles();
    }
}
