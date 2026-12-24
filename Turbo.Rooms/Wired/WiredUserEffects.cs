using System.Collections.Immutable;
using System.Linq;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Snapshots.Wired.Variables;
using Turbo.Rooms.Configuration;
using Turbo.Rooms.Object.Logic.Furniture.Floor;

namespace Turbo.Rooms.Wired;

/// <summary>
/// The avatar effects "Give User Effect" and "User Has Effect" offer, and the one an effect furni
/// names (habbo-js 140 <c>UnknownDefaultActionType_84d688</c>,
/// <c>UnknownDefaultConditionType_e4c7cb</c>).
/// </summary>
internal static class WiredUserEffects
{
    /// <summary>"None", which the client lists first and "Use selected effect furniture" after it.</summary>
    public const int NONE = 0;

    /// <summary>None, then the hotel's list (<see cref="WiredConfig.UserEffectIds"/>) in its order.</summary>
    public static ImmutableArray<int> Offered(WiredConfig config) =>
        [NONE, .. config.UserEffectIds.Where(x => x > NONE).Distinct()];

    public static WiredEffectsContextSnapshot Context(WiredConfig config) =>
        new() { ContextType = WiredContextType.Effects, EffectIds = Offered(config) };

    /// <summary>
    /// The effect a furni puts on whoever uses or enters it; null when it is no such furni. One
    /// whose effect is none is no effect furni (official client capture 2026-12-23: smashed
    /// baubles, <c>0,3000</c>, are refused).
    /// </summary>
    public static int? EffectOf(IRoomFloorItem item) =>
        item.Logic
            is FurnitureEffectAreaLogic
                or FurnitureEffectTileLogic
                or FurnitureEffectTrapLogic
                or FurnitureEffectBoxLogic
                or FurnitureEffectProviderLogic
        && AvatarEffectFurni.EffectIdOf(item.Definition) is > NONE and var effectId
            ? effectId
            : null;
}
