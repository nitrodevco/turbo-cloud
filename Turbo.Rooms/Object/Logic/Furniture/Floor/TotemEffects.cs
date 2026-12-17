using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Turbo.Primitives.Furniture.Snapshots;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor;

/// <summary>
/// The combinations of a totem that give an avatar effect, as the planet's definition lists them
/// in its <c>customparams</c>, which Habbo's furni data gives it: <c>(2,5,2=23)</c> is legs in
/// state 2 under a head in state 5 under a planet in state 2, for effect 23.
/// </summary>
internal static partial class TotemEffects
{
    /// <summary>
    /// The Totem Planet's own, for a definition of it that came without: Morningstar has them in
    /// its code. One of another totem without any gives nothing.
    /// </summary>
    private const string TOTEM_PLANET = "(2,5,2=23),(7,10,0=24),(9,12,1=25),(10,9,2=26)";

    /// <summary>The effect of each combination of legs, head and planet states.</summary>
    public static IReadOnlyDictionary<(int Legs, int Head, int Planet), int> Of(
        FurnitureDefinitionSnapshot definition
    )
    {
        var effects = Parse(definition.CustomParams ?? string.Empty);

        return effects.Count == 0 && definition.Name == FurnitureTotemPlanetLogic.LOGIC_NAME
            ? Parse(TOTEM_PLANET)
            : effects;
    }

    private static Dictionary<(int Legs, int Head, int Planet), int> Parse(string customParams)
    {
        var effects = new Dictionary<(int Legs, int Head, int Planet), int>();

        foreach (Match match in Combination().Matches(customParams))
        {
            var numbers = match
                .Groups.Values.Skip(1)
                .Select(x => int.Parse(x.Value, CultureInfo.InvariantCulture))
                .ToArray();

            effects[(numbers[0], numbers[1], numbers[2])] = numbers[3];
        }

        return effects;
    }

    [GeneratedRegex(
        @"\(\s*([0-9]{1,6})\s*,\s*([0-9]{1,6})\s*,\s*([0-9]{1,6})\s*=\s*([0-9]{1,6})\s*\)"
    )]
    private static partial Regex Combination();
}
