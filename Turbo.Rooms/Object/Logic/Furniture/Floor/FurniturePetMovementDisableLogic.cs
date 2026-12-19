using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor;

/// <summary>
/// The Pet Movement Disabler (<c>conf_pet_movement_disable</c>). While one in the room is switched
/// on, no pet takes a walk of its own (<c>RoomPetModule.IsMovementDisabled</c>): it neither wanders
/// nor goes to a drink, food, toy or nest unasked, and one walking where it chose to go when the
/// disabler is switched on stops on the tile it is stepping onto. Pets still sit, lie down, gesture
/// and speak where they stand. Switching it answers with its new state only: it is not a flag of
/// <c>ConfigurationItemStates</c> (official client capture 2026-12-19: a free dog walked 7 times in
/// 100 s while it was off and never in 45 s while it was on; switched on mid-walk, it finished the
/// step it had begun and stood). Whether it holds back a walk the owner commands was not seen: the
/// pets tried were too unhappy to obey either way, so commands and wired still move pets.
/// </summary>
[RoomObjectLogic("pet_movement_disable")]
public class FurniturePetMovementDisableLogic(
    IStuffDataFactory stuffDataFactory,
    IRoomFloorItemContext ctx
) : FurnitureRoomSwitchLogic(stuffDataFactory, ctx)
{
    public override async Task OnStateChangedAsync(CancellationToken ct)
    {
        await base.OnStateChangedAsync(ct);

        if (IsOn)
            await PetModule.StopOwnWalksAsync(ct);
    }

    public override async Task OnAttachAsync(CancellationToken ct)
    {
        await base.OnAttachAsync(ct);

        if (IsOn)
            await PetModule.StopOwnWalksAsync(ct);
    }
}
