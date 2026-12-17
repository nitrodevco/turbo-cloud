using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Rooms.Object.Avatars;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor;

/// <summary>
/// The Costume Gate (<c>costume_gate</c>, "Only Habbos wearing a costume can enter"): a costume
/// is what the Costume Hopper takes for one (<see cref="IRoomPlayer.WearsCostume"/>). Room rights
/// change nothing, and pets and bots never pass. Nobody is told why: the client's "No normals
/// allowed!" window speaks of the hopper, and it has none for this gate.
/// </summary>
[RoomObjectLogic(LOGIC_NAME)]
public class FurnitureCostumeGateLogic(
    IStuffDataFactory stuffDataFactory,
    IRoomFloorItemContext ctx
) : FurniturePassageGateLogic(stuffDataFactory, ctx)
{
    /// <summary>Its classname, which the gamedata import gives a new definition of it as its logic.</summary>
    public const string LOGIC_NAME = "costume_gate";

    public override bool Admits(IRoomAvatar avatar) => avatar is IRoomPlayer { WearsCostume: true };
}
