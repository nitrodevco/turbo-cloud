using System.Reflection;
using Turbo.Gamedata.Furniture;
using Turbo.Gamedata.Furniture.Behaviours;
using Turbo.Primitives.Furniture;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Rooms.Object.Logic;
using Turbo.Rooms.Object.Logic;
using Turbo.Rooms.Object.Logic.Furniture.Floor;

namespace Turbo.Tests.Support;

/// <summary>The logic the furni library gives a definition it imports, as it decides it.</summary>
internal static class NewDefinitions
{
    /// <summary>The logics core registers for floor furni.</summary>
    public static IReadOnlySet<string> FloorLogics { get; } =
        RoomObjectLogics
            .In(typeof(FurnitureFloorLogic).Assembly)
            .Where(x =>
                RoomObjectLogics.CanRun(ProductType.Floor, RoomObjectLogics.ContextOf(x.Type))
            )
            .Select(x => x.Key)
            .ToHashSet(StringComparer.Ordinal);

    /// <summary>
    /// The logic a new floor definition of this classname gets, its asset file naming
    /// <paramref name="clientLogic"/> and its furnidata the client category
    /// <paramref name="clientCategory"/>, on a hotel whose installed packs have
    /// <paramref name="behaviours"/> (no packs unless given).
    /// </summary>
    public static string LogicOf(
        string className,
        string? clientLogic,
        string? clientCategory,
        IReadOnlySet<string> registered,
        FurnitureBehaviourSet? behaviours = null
    )
    {
        var definition = FurnitureRecords.Blank(
            ProductType.Floor,
            0,
            className,
            DefaultFurnitureLogic.FLOOR
        );
        definition.ClientCategory = clientCategory;

        return FurnitureDrafts.LogicOf(
            definition,
            clientLogic,
            registered,
            behaviours ?? FurnitureBehaviourSet.BuiltIn
        );
    }

    /// <summary>
    /// The logic a new floor definition of this classname and special type gets from core, its
    /// asset file and furnidata saying nothing more.
    /// </summary>
    public static string LogicOf(
        string className,
        FurnitureCategory category = FurnitureCategory.Default
    )
    {
        var definition = FurnitureRecords.Blank(
            ProductType.Floor,
            0,
            className,
            DefaultFurnitureLogic.FLOOR
        );
        definition.FurniCategory = category;

        return FurnitureDrafts.LogicOf(
            definition,
            null,
            FloorLogics,
            FurnitureBehaviourSet.BuiltIn
        );
    }

    /// <summary>The key a logic class registers under.</summary>
    public static string KeyOf(Type logic) =>
        logic.GetCustomAttribute<RoomObjectLogicAttribute>(false)!.Key;
}
