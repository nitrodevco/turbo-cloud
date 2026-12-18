using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Furniture.Wall;
using Turbo.Primitives.Rooms.Object.Logic;
using Turbo.Runtime.AssemblyProcessing;

namespace Turbo.Rooms.Object.Logic;

/// <summary>
/// Which furni logic exists, and for which kind of furni. The room registers the classes
/// <see cref="In"/> finds and runs each item on the one its definition's logic column names; the
/// Morningstar import asks the same of core's logic (<c>ImportStartup</c>), so a definition it
/// makes names a logic the server has for its kind.
/// </summary>
public static class RoomObjectLogics
{
    /// <summary>The <c>[RoomObjectLogic]</c> classes in an assembly, with the key each registers under.</summary>
    public static IEnumerable<(Type Type, string Key)> In(Assembly asm)
    {
        foreach (var concrete in AssemblyExplorer.FindAssignees(asm, typeof(IRoomObjectLogic)))
            if (concrete?.GetCustomAttribute<RoomObjectLogicAttribute>(false) is { } attribute)
                yield return (concrete, attribute.Key);
    }

    /// <summary>
    /// The context a logic class is made with (its constructor's), which says what kind of object
    /// it is for: <c>IRoomFloorItemContext</c> for floor furni, <c>IRoomWallItemContext</c> for
    /// wall furni.
    /// </summary>
    public static Type ContextOf(Type logic) =>
        logic
            .GetConstructors()
            .SelectMany(x => x.GetParameters())
            .Select(x => x.ParameterType)
            .FirstOrDefault(x => x.IsAssignableTo(typeof(IRoomObjectContext)))
        ?? throw new InvalidOperationException(
            $"{logic.Name} takes no room object context in its constructor."
        );

    /// <summary>Whether a furni of the kind can run a logic made with that context.</summary>
    public static bool CanRun(ProductType type, Type contextType) =>
        contextType.IsAssignableFrom(
            type == ProductType.Wall ? typeof(IRoomWallItemContext) : typeof(IRoomFloorItemContext)
        );
}
