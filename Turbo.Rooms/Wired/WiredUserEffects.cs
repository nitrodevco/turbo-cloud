using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Turbo.Primitives.Furniture.Providers;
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

    private const string EFFECT_BOX_PREFIX = "fxbox_";
    private const int MAX_EFFECT_BOXES = 1000;

    /// <summary>None, then the hotel's list (<see cref="WiredConfig.UserEffectIds"/>).</summary>
    public static ImmutableArray<int> Offered(
        WiredConfig config,
        IFurnitureDefinitionProvider definitions
    )
    {
        var effectIds =
            config.UserEffectIds.Length > 0
                ? config.UserEffectIds
                : definitions
                    .FindNames(EFFECT_BOX_PREFIX, MAX_EFFECT_BOXES)
                    .Select(definitions.TryGetDefinitionByName)
                    .Select(x => x is null ? null : AvatarEffectFurni.EffectIdOf(x))
                    .OfType<int>();

        return [NONE, .. effectIds.Where(x => x > NONE).Distinct().Order()];
    }

    public static WiredEffectsContextSnapshot Context(
        WiredConfig config,
        IFurnitureDefinitionProvider definitions
    ) => new() { ContextType = WiredContextType.Effects, EffectIds = Offered(config, definitions) };

    /// <summary>The effect a furni puts on whoever uses or enters it; null when it is no such furni.</summary>
    public static int? EffectOf(IRoomFloorItem item) =>
        item.Logic
            is FurnitureEffectAreaLogic
                or FurnitureEffectBoxLogic
                or FurnitureEffectProviderLogic
            ? AvatarEffectFurni.EffectIdOf(item.Definition)
            : null;
}
