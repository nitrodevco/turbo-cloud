using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Object.Avatars;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor;

/// <summary>
/// The Costume Hopper (<c>hween12_costume_hopper</c>, "Only Habbos in costume can enter"): a
/// hopper for a player wearing a costume (<see cref="IRoomPlayer.WearsCostume"/>). Anyone else is
/// shown "No normals allowed!" (<see cref="CustomUserNotificationType.CostumeHopper"/>).
/// </summary>
[RoomObjectLogic(LOGIC_NAME)]
public class FurnitureCostumeHopperLogic(
    IStuffDataFactory stuffDataFactory,
    IRoomFloorItemContext ctx
) : FurnitureHopperLogic(stuffDataFactory, ctx)
{
    /// <summary>Its classname, which the gamedata import gives a new definition of it as its logic.</summary>
    public const string LOGIC_NAME = "hween12_costume_hopper";

    protected override CustomUserNotificationType RefusalCode =>
        CustomUserNotificationType.CostumeHopper;

    protected override bool MeetsRequirement(IRoomPlayer player) => player.WearsCostume;
}
