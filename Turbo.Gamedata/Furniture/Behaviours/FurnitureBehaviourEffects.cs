using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Turbo.Primitives.Furniture.ExtraData;
using Turbo.Primitives.Packs;

namespace Turbo.Gamedata.Furniture.Behaviours;

/// <summary>
/// The effects a crackable of a pack takes (<see cref="CrackableData.RequiredEffectId"/>,
/// <see cref="CrackableData.RequiredEffectIds"/>), which its item may name in braces: every
/// other effect a behaviour says is a number.
/// </summary>
internal static class FurnitureBehaviourEffects
{
    /// <summary>The item with each effect written over by <paramref name="numbers"/>; the one given is left as it is.</summary>
    public static FurnitureBehaviourItem Write(
        FurnitureBehaviourItem item,
        ContentTranslation numbers
    )
    {
        if (item.Crackable is null)
            return item;

        var crackable = item.Crackable.DeepClone().AsObject();

        foreach (
            var property in new[]
            {
                nameof(CrackableData.RequiredEffectId),
                nameof(CrackableData.RequiredEffectIds),
            }
        )
            FurnitureContentNumbers.Write(crackable, property, ContentNumberKind.Effect, numbers);

        return item with
        {
            Crackable = crackable,
        };
    }

    /// <summary>
    /// The item checked and whole (<see cref="FurnitureBehaviour.Of"/>), its effects named as it
    /// names them. What checks it reads numbers, so each name is a number no effect has until
    /// it has been.
    /// </summary>
    public static FurnitureBehaviourItem Whole(FurnitureBehaviourItem item)
    {
        var names = new List<string>();
        var numbered = Write(
            item,
            new ContentTranslation(
                (_, token) =>
                {
                    if (ContentNumberTable.NameIn(token) is not { } name)
                        return token;

                    names.Add(ContentNumberTable.Named(name));

                    return StandIn(names.Count - 1);
                }
            )
        );
        var named = names
            .Select((name, at) => (name, at))
            .ToDictionary(x => StandIn(x.at), x => x.name, StringComparer.Ordinal);

        return Write(
            FurnitureBehaviour.Of(numbered).ToItem(),
            new ContentTranslation((_, token) => named.GetValueOrDefault(token, token))
        );
    }

    private static string StandIn(int at) =>
        (int.MinValue + at).ToString(CultureInfo.InvariantCulture);
}
