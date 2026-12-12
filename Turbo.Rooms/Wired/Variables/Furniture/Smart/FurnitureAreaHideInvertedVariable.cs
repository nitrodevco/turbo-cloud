using Turbo.Primitives.Furniture;
using Turbo.Rooms.Grains;

namespace Turbo.Rooms.Wired.Variables.Furniture.Smart;

/// <summary><c>~area_hide.inverted</c>: Whether everything but the area is hidden (1) or the area (0).</summary>
public sealed class FurnitureAreaHideInvertedVariable(RoomGrain roomGrain)
    : FurnitureAreaHideFlagVariable(roomGrain)
{
    protected override string VariableName => "~area_hide.inverted";

    protected override int Index => AreaHideValues.INVERT;
}
