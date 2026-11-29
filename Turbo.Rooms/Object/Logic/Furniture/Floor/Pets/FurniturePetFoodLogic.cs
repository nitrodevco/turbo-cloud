using System;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Movements;
using Turbo.Primitives.Pets.Enums;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Object.Avatars;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Pets;

/// <summary>
/// Pet food (bones, sardines, a hay bucket...): eaten, never refilled. It comes from the
/// catalogue at state 0, full, and each meal eats a level, shown at once (1, 2, ...); the meal
/// at its last state eats it up and it leaves the room. No official pet was recorded eating, so
/// this is inference: a bought food stands at 0 and must show food (an official hay bucket stood
/// at 0, uneaten, in room "saddle club", 2026-10-17), and Arcturus counts it up and deletes it
/// the same way. It counted down from its last state like a drink and was full again after
/// <c>SupplyRefillMs</c>: a fresh one jumped to its last state at the first meal, and pets came
/// back to one they had eaten up.
/// </summary>
[RoomObjectLogic("pet_food")]
public class FurniturePetFoodLogic(IStuffDataFactory stuffDataFactory, IRoomFloorItemContext ctx)
    : FurniturePetSupplyLogic(stuffDataFactory, ctx)
{
    public override PetSupplyType SupplyType => PetSupplyType.Food;

    protected override async Task ServeAsync(IRoomPet pet, int left, CancellationToken ct)
    {
        var config = _roomGrain._petConfig;
        var eaten = GetState() + 1;

        // The food goes first and the pet is fed second, so a write that fails leaves no last
        // bite to be eaten again. The client shows the last of it until the meal is over.
        if (eaten >= _ctx.Definition.TotalStates)
            await ActionModule.DeleteItemByIdAsync(
                ActionContext.CreateForSystem(_ctx.RoomId),
                _ctx.ObjectId,
                MovementCause.New(MovementCauses.PET_EAT, 0, _ctx.ObjectId.Value),
                ct,
                removeDelayMs: config.ActionDurationMs,
                byOwner: false
            );
        else
            await SetStateAsync(eaten);

        await PetModule.SupplyNutritionAsync(
            pet,
            _ctx.RoomObject.OwnerId,
            Guid.NewGuid().ToString("N"),
            config.FoodNutrition,
            ct
        );
        pet.AddStatus(AvatarStatusType.Eat, string.Empty);
        pet.ActionExpiresAtMs = NowMs() + config.ActionDurationMs;

        await PetModule.SayVocalAsync(pet, "EATING", ct);
    }
}
