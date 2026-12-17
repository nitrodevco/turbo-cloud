using System.Collections.Generic;
using System.Linq;
using Turbo.Primitives.Furniture;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor;

/// <summary>
/// A piece of a totem (<see cref="TotemStates"/>): legs, the head stacked on them, and the planet
/// on top. What each does depends on the others on its tile.
/// </summary>
public abstract class FurnitureTotemPieceLogic(
    IStuffDataFactory stuffDataFactory,
    IRoomFloorItemContext ctx
) : FurnitureFloorLogic(stuffDataFactory, ctx)
{
    /// <summary>The pieces of one kind on a tile, lowest first.</summary>
    protected IEnumerable<TPiece> PiecesOn<TPiece>(int tileIdx)
        where TPiece : FurnitureTotemPieceLogic =>
        FurniModule
            .GetFloorItemsOnTile(tileIdx)
            .OrderBy(x => x.Z.Value)
            .Select(x => x.Logic)
            .OfType<TPiece>();

    /// <summary>The nearest piece of a kind under this one, or null.</summary>
    protected internal TPiece? Under<TPiece>()
        where TPiece : FurnitureTotemPieceLogic =>
        PiecesOn<TPiece>(_ctx.GetTileIdx())
            .LastOrDefault(x => x.Context.RoomObject.Z < _ctx.RoomObject.Z);
}
