using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Object.Avatars;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;
using Turbo.Primitives.Rooms.Wired;
using Turbo.Rooms.Wired;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Actions;

/// <summary>
/// "Pet Walks to Furni" (habbo-js 140 <c>UnknownDefaultActionType_b4312b</c>): the pet the text
/// names, or the pets among the selected users, walk to one of the furni. Names compare as a
/// bot's do, and the furni and its tile are drawn as "Bot Walks to Furni" draws them (inference).
/// </summary>
[RoomObjectLogic("wf_act_pet_move")]
public class WiredActionPetWalkToFurni(
    IStuffDataFactory stuffDataFactory,
    IRoomFloorItemContext ctx
) : FurnitureWiredActionLogic(stuffDataFactory, ctx)
{
    // TextInputParam("", 32, ...)
    private const int PET_NAME_MAX_LENGTH = 32;

    public override int WiredCode => (int)WiredActionType.PET_WALK_TO_FURNI;

    protected override int GetStringParamMaxLength() => PET_NAME_MAX_LENGTH;

    public override List<WiredFurniSourceType[]> GetAllowedFurniSources() => [WiredSources.Furni];

    public override List<WiredPlayerSourceType[]> GetAllowedPlayerSources() =>
        [
            [WiredPlayerSourceType.PetByName, .. WiredSources.Users],
        ];

    public override async Task<bool> ExecuteAsync(IWiredExecutionContext ctx, CancellationToken ct)
    {
        var selection = ctx.GetSelection(this);
        var items = GetFloorItems(selection);

        if (items.Count == 0)
            return false;

        var name = GetStringParam();
        var byName = GetPlayerSources().Any(slot => slot.Contains(WiredPlayerSourceType.PetByName));
        var pets = byName
            ? PetModule.Pets.Where(x => name.Length > 0 && NamesMatch(x.Name, name))
            : GetAvatars(selection).OfType<IRoomPet>();
        var done = false;

        foreach (var pet in pets.ToList())
        {
            // A ridden pet goes where its rider does.
            if (pet.IsRiding)
                continue;

            var item = items[Random.Shared.Next(items.Count)];

            pet.FollowObjectId = -1;
            pet.TargetItemId = -1;

            done |=
                BotModule.IsOnItem(pet, item) || await BotModule.WalkTowardItemAsync(pet, item, ct);
        }

        return done;
    }
}
