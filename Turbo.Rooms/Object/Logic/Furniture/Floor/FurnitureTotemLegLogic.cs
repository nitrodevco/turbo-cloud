using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor;

/// <summary>
/// A totem's legs (<c>totem_leg</c>, "Sacred Fire"; the Jungle Totem Base): a use steps them
/// through their animals and colours (<see cref="TotemStates"/>), and the head on top of them
/// takes the colour. Whatever changes what stands under a head, so does taking the legs away.
/// </summary>
[RoomObjectLogic(LOGIC_NAME)]
public class FurnitureTotemLegLogic(IStuffDataFactory stuffDataFactory, IRoomFloorItemContext ctx)
    : FurnitureTotemPieceLogic(stuffDataFactory, ctx)
{
    public const string LOGIC_NAME = "totem_leg";

    public override async Task OnStateChangedAsync(CancellationToken ct)
    {
        await base.OnStateChangedAsync(ct);
        await ColourHeadsOnAsync(_ctx.GetTileIdx());
    }

    public override async Task OnPlaceAsync(ActionContext ctx, CancellationToken ct)
    {
        await base.OnPlaceAsync(ctx, ct);
        await ColourHeadsOnAsync(_ctx.GetTileIdx());
    }

    public override async Task OnMoveAsync(ActionContext ctx, int prevIdx, CancellationToken ct)
    {
        await base.OnMoveAsync(ctx, prevIdx, ct);
        await ColourHeadsOnAsync(prevIdx);
        await ColourHeadsOnAsync(_ctx.GetTileIdx());
    }

    public override async Task OnPickupAsync(ActionContext ctx, CancellationToken ct)
    {
        await base.OnPickupAsync(ctx, ct);
        await ColourHeadsOnAsync(_ctx.GetTileIdx());
    }

    private async Task ColourHeadsOnAsync(int tileIdx)
    {
        foreach (var head in PiecesOn<FurnitureTotemHeadLogic>(tileIdx).ToArray())
            await head.TakeColourAsync();
    }
}
