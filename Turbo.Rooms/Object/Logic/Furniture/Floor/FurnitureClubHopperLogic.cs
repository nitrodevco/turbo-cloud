using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Object.Avatars;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor;

/// <summary>
/// The HC Room Hopper (<c>vip_hopper</c>, "Room Hopper. For HCs only."): a hopper for Habbo Club
/// members. Anyone else is shown "To use this Hopper you need to be a member of Habbo HC!"
/// (<see cref="CustomUserNotificationType.VipHopper"/>).
/// </summary>
[RoomObjectLogic(LOGIC_NAME)]
public class FurnitureClubHopperLogic(IStuffDataFactory stuffDataFactory, IRoomFloorItemContext ctx)
    : FurnitureHopperLogic(stuffDataFactory, ctx)
{
    /// <summary>Its classname, which the gamedata import gives a new definition of it as its logic.</summary>
    public const string LOGIC_NAME = "vip_hopper";

    protected override CustomUserNotificationType RefusalCode =>
        CustomUserNotificationType.VipHopper;

    protected override Task<bool> MeetsRequirementAsync(IRoomPlayer player, CancellationToken ct) =>
        Task.FromResult(player.HasHabboClubAt(UtcNow));
}
