using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Inventory;
using Turbo.Primitives.Orleans;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Primitives.Rooms.Object.Avatars;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Logic;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor;

/// <summary>
/// The Costume Hopper (<c>hween12_costume_hopper</c>, "Only Habbos in costume can enter"): a
/// hopper for a player wearing a costume, an effect of theirs whose sub type is
/// <see cref="AvatarEffectSubTypes.COSTUME"/> (the client's own test, on its "Get a costume"
/// button). Anyone else is shown "No normals allowed!"
/// (<see cref="CustomUserNotificationType.CostumeHopper"/>). The room knows only which effect
/// the avatar wears; whether it is a costume is the player's effects grain's to say, which
/// answers from memory and interleaved.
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

    protected override async Task<bool> MeetsRequirementAsync(
        IRoomPlayer player,
        CancellationToken ct
    )
    {
        if (player.EffectId <= 0)
            return false;

        // An effect the hotel put on them (a ride, a game team) is never in their own list.
        var effects = await GrainFactory.GetPlayerEffectGrain(player.PlayerId).GetEffectsAsync(ct);

        return effects.Any(effect =>
            effect.Type == player.EffectId && effect.SubType == AvatarEffectSubTypes.COSTUME
        );
    }
}
