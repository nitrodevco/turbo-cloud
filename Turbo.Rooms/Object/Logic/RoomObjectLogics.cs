using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Turbo.Database.Furniture;
using Turbo.Primitives.Furniture;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Furniture.Snapshots;
using Turbo.Primitives.Rooms.Object;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Object.Furniture.Wall;
using Turbo.Primitives.Rooms.Object.Logic;
using Turbo.Rooms.Object.Logic.Furniture.Floor;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Games;
using Turbo.Rooms.Object.Logic.Furniture.Floor.Highscore;
using Turbo.Runtime.AssemblyProcessing;

namespace Turbo.Rooms.Object.Logic;

/// <summary>
/// Which furni logic exists, and which one a definition runs. The room registers the classes
/// <see cref="In"/> finds and makes each item's logic from <see cref="Resolve"/>; the Morningstar
/// import asks both questions of its definitions too (<c>ImportStartup</c>), so an imported item's
/// data is written for the logic its room will give it.
/// </summary>
public static class RoomObjectLogics
{
    private const string WIRED_CLASSNAME_PREFIX = "wf_";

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
    /// wall furni, an avatar's for the avatars.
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

    /// <summary>
    /// The logic a definition runs: the one its <c>logic</c> column names
    /// (<paramref name="logicType"/>), unless the definition says more. Plain furniture becomes a
    /// water area named in <paramref name="waterLogicByDefinition"/>, a recolorable block by its
    /// class, or a multi-height block by its custom params. Plain furniture, or a logic nothing
    /// registered for its kind (<paramref name="isRegistered"/>), becomes game furni (team gates,
    /// scoreboards, Banzai tiles), clothing, a highscore board, a stock furni whose logic has another
    /// name (a pet product, a wired chest or contract, a badge display, an Ancient box, a counter, a ball or puck, a pressure plate, a totem:
    /// <see cref="StockFurnitureLogics"/>) or a registered wired box, by its classname or furnidata
    /// category. Each step sees what the step before it chose.
    /// </summary>
    public static string Resolve(
        string logicType,
        FurnitureDefinitionSnapshot definition,
        Func<string, bool> isRegistered,
        IReadOnlyDictionary<string, string> waterLogicByDefinition
    )
    {
        if (
            logicType == DefaultFurnitureLogic.FLOOR
            && waterLogicByDefinition.TryGetValue(definition.Name, out var waterLogic)
        )
            logicType = waterLogic;

        // Habbo's recolorable furni (the 2026-10 building and alphabet blocks) are known by their
        // classnames, so a definition imported after MapRecolorableFurnitureLogic ran still keeps
        // a colour; their multi-height blocks step down in that logic too.
        if (
            logicType == DefaultFurnitureLogic.FLOOR
            && RecolorableData.IsRecolorableClass(definition.Name)
        )
            logicType = RecolorableData.LOGIC_NAME;

        // A building block's height follows its state; its definition says so only through
        // its customparams (the step down per state), its logic column being the default.
        if (
            logicType == DefaultFurnitureLogic.FLOOR
            && MultiHeightFurniture.StepOf(definition) is not null
        )
            logicType = MultiHeightFurniture.LOGIC_NAME;

        // The team gates, team scoreboards and Banzai tiles are known by their classnames (GameFurniture).
        if (
            Replaceable(logicType, isRegistered)
            && GameFurniture.LogicOf(definition.Name) is { } game
        )
            logicType = game;

        // Clothing furni are known by their furnidata specialtype (figure_purchasable_set), which
        // hotels set without a logic of their own.
        if (
            Replaceable(logicType, isRegistered)
            && definition.FurniCategory == FurnitureCategory.FigurePurchasableSet
        )
            logicType = FurniturePurchasableClothingLogic.LOGIC_NAME;

        // A highscore board is known by its classname (highscore_perteam*2 and so on).
        if (
            Replaceable(logicType, isRegistered)
            && HighscoreBoards.TryParse(definition.Name, out _, out _)
        )
            logicType = HighscoreBoards.LOGIC_NAME;

        // So are Habbo's stock furni whose logic has another name: the pet products, the wired
        // chests and contracts, the badge displays and the Ancient boxes. Their migrations mapped
        // only the definitions a hotel had when they ran, so one imported after them (every one,
        // on a new hotel) was plain furniture: a chest that never held anything.
        if (
            Replaceable(logicType, isRegistered)
            && StockFurnitureLogics.LogicOf(definition.Name) is { } stock
            && isRegistered(stock)
        )
            logicType = stock;

        // A wired box's logic is its classname. A definition whose logic column names something
        // else (left at the default, or a name never registered) would make the box plain
        // furniture that never opens its editor, so the classname wins for wired boxes.
        if (
            Replaceable(logicType, isRegistered)
            && definition.Name.StartsWith(WIRED_CLASSNAME_PREFIX, StringComparison.Ordinal)
            && isRegistered(definition.Name)
        )
            logicType = definition.Name;

        return logicType;
    }

    private static bool Replaceable(string logicType, Func<string, bool> isRegistered) =>
        logicType == DefaultFurnitureLogic.FLOOR || !isRegistered(logicType);
}
