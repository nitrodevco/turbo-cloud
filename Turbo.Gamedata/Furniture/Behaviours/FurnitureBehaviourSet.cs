using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Linq;

namespace Turbo.Gamedata.Furniture.Behaviours;

/// <summary>
/// The behaviours the installed packs have, by the furni's classname
/// (<see cref="FurnitureBehaviourLibrary"/>): what the furni library gives a definition as it
/// makes it or sets its logic, and what it names the logic of a furni by.
/// </summary>
internal sealed class FurnitureBehaviourSet
{
    public static readonly FurnitureBehaviourSet Empty = new([]);

    private readonly FrozenDictionary<string, FurnitureBehaviour> _byFurni;

    /// <summary>Under a classname two of <paramref name="behaviours"/> have, the first.</summary>
    public FurnitureBehaviourSet(IEnumerable<FurnitureBehaviour> behaviours) =>
        _byFurni = behaviours
            .GroupBy(x => x.Furni, StringComparer.Ordinal)
            .ToFrozenDictionary(x => x.Key, x => x.First(), StringComparer.Ordinal);

    /// <summary>What a pack has for the furni of exactly this classname; null when none has it.</summary>
    public FurnitureBehaviour? Find(string className) => _byFurni.GetValueOrDefault(className);

    /// <summary>The logic a pack's behaviour gives the furni; null when no pack has one for it.</summary>
    public string? LogicOf(string className) => Find(className)?.Logic;

    /// <summary>Every behaviour of one logic.</summary>
    public IEnumerable<FurnitureBehaviour> On(string logic) =>
        _byFurni.Values.Where(x => x.Logic == logic);
}
