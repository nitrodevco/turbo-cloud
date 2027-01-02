using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using Turbo.Database.Entities.Furniture;
using Turbo.Database.Furniture;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Rooms.Enums;

namespace Turbo.Gamedata.Furniture.Behaviours;

/// <summary>
/// What furni do, by classname: what the installed packs say
/// (<see cref="FurnitureBehaviourLibrary"/>), and for a furni none of them names, what the server
/// knows of Habbo's (<see cref="FurnitureBehaviours"/>). It is what the furni library gives a
/// definition as it makes it or sets its logic, and what it names the logic of a furni by.
/// </summary>
internal sealed class FurnitureBehaviourSet
{
    private static readonly FrozenDictionary<string, FurnitureBehaviour> HABBOS = Habbos()
        .ToFrozenDictionary(x => x.Furni, StringComparer.Ordinal);

    /// <summary>What the server knows alone: a hotel with no pack that says what a furni does.</summary>
    public static readonly FurnitureBehaviourSet BuiltIn = new([]);

    private readonly FrozenDictionary<string, FurnitureBehaviour> _byFurni;

    /// <summary>Under a classname two of <paramref name="packs"/> have, the first.</summary>
    public FurnitureBehaviourSet(IEnumerable<FurnitureBehaviour> packs) =>
        _byFurni = packs
            .GroupBy(x => x.Furni, StringComparer.Ordinal)
            .ToFrozenDictionary(x => x.Key, x => x.First(), StringComparer.Ordinal);

    /// <summary>
    /// What a pack has for the furni of exactly this classname, else what the server knows of it;
    /// null when neither has it.
    /// </summary>
    public FurnitureBehaviour? Find(string className) => OfPacks(className) ?? HabbosOf(className);

    /// <summary>What an installed pack has for the furni of exactly this classname; null when none has any.</summary>
    public FurnitureBehaviour? OfPacks(string className) => _byFurni.GetValueOrDefault(className);

    /// <summary>
    /// What the server knows of the furni, whatever a pack says; null when it is none of its
    /// lists. A colour variant (<c>rare_icecream*3</c>) does what the furni it is a colour of does.
    /// </summary>
    public static FurnitureBehaviour? HabbosOf(string className) =>
        HABBOS.GetValueOrDefault(FurnitureBehaviours.BaseName(className)) is { } known
            ? known with
            {
                Furni = className,
            }
            : null;

    /// <summary>
    /// Whether the definition does what an installed pack says of its furni, and so runs a logic no
    /// item of the furni has to name. Not one staff gave another logic, nor one whose behaviour
    /// they removed.
    /// </summary>
    public bool IsOn(FurnitureDefinitionEntity definition) =>
        definition.ProductType == ProductType.Floor
        && OfPacks(definition.Name) is { } behaviour
        && behaviour.Logic == definition.Logic;

    /// <summary>The logic the furni's behaviour gives it; null for one with none.</summary>
    public string? LogicOf(string className) => Find(className)?.Logic;

    /// <summary>
    /// The classnames with a behaviour of one logic. The server's own stand for their colour
    /// variants too, which <see cref="Find"/> knows and this does not list.
    /// </summary>
    public IEnumerable<string> On(string logic) =>
        _byFurni
            .Values.Concat(HABBOS.Values.Where(x => !_byFurni.ContainsKey(x.Furni)))
            .Where(x => x.Logic == logic)
            .Select(x => x.Furni);

    /// <summary>The server's lists as a pack's items would say them, so the two compare as equals.</summary>
    private static IEnumerable<FurnitureBehaviour> Habbos() =>
        [
            .. FurnitureBehaviours.CrackablesByName.Select(x =>
                FurnitureBehaviour.Of(
                    new FurnitureBehaviourItem
                    {
                        Furni = x.Key,
                        Usage = (FurnitureUsageType)x.Value.Usage,
                        States = x.Value.States,
                        Crackable = Section(x.Value.Crackable),
                    }
                ) with
                {
                    Walkable = x.Value.Walkable,
                }
            ),
            .. FurnitureBehaviours.VendingByName.Select(x =>
                FurnitureBehaviour.Of(
                    new FurnitureBehaviourItem
                    {
                        Furni = x.Key,
                        Usage = (FurnitureUsageType)x.Value.Usage,
                        Vending = Section(x.Value.Vending),
                    }
                )
            ),
            .. FurnitureBehaviours.CraftingByName.Select(x =>
                FurnitureBehaviour.Of(
                    new FurnitureBehaviourItem { Furni = x.Key, Crafting = Section(x.Value) }
                )
            ),
        ];

    private static JsonObject Section(string json) => JsonNode.Parse(json)!.AsObject();
}
