using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Turbo.Assets.Nitro;

namespace Turbo.Assets.Conversion;

/// <summary>
/// The number an effect library is known by, and the effect numbers it names.
/// <list type="bullet">
/// <item>The client plays effect <c>n</c> from the animation named <c>fx.n</c>, so the number in
/// a library's animation name is the effect it is.</item>
/// <item>Its sprites, and the pictures they are drawn from, are named with the number too
/// (<c>fx33_1</c>, <c>std_fx33_2_1</c>, <c>h_std_fx33_1_1_0_0</c>), and the client finds a
/// picture by name across every library it has loaded.</item>
/// <item>A library may name pictures another one carries: Habbo's blue Freeze shield (51) is
/// drawn from the red one's (<c>std_fx49_1_1</c>).</item>
/// </list>
/// So an effect the hotel knows by another number is renamed in its own library and in every
/// library that names it (<see cref="Renumber"/>).
/// </summary>
public static partial class EffectLibraryNumbers
{
    private const string ANIMATIONS = "animations";
    private const string NAME = "name";
    private const string ANIMATION_PREFIX = "fx.";
    private const string TOKEN_PREFIX = "fx";

    /// <summary>The fields of an animation that name a sprite, or the picture one is drawn from.</summary>
    private static readonly HashSet<string> NAMING = new(StringComparer.Ordinal)
    {
        "id",
        "member",
        "base",
    };

    /// <summary>An effect's number in a name: <c>fx33</c> at its start or after a separator, and not the start of a longer number.</summary>
    [GeneratedRegex(
        @"(?<![A-Za-z0-9])fx(0|[1-9][0-9]{0,8})(?![0-9])",
        RegexOptions.CultureInvariant
    )]
    private static partial Regex Token();

    /// <summary>
    /// The effect the library is: the number in its animation's name. Null for a library that
    /// is no numbered effect (a dance is <c>dance.1</c>), or has no animation.
    /// </summary>
    public static int? Read(NitroBundle bundle, string name)
    {
        if (bundle.AssetData(name)?[ANIMATIONS] is not JsonArray animations)
            return null;

        foreach (var animation in animations.OfType<JsonObject>())
            if (NumberOf(animation) is { } number)
                return number;

        return null;
    }

    /// <summary>
    /// One of Habbo's libraries in the hotel's numbers: each of these effects renamed wherever
    /// the library names it - its animation, its sprites, the pictures it carries and the ones
    /// it names in another library. The same bundle when it names none of them.
    /// </summary>
    /// <param name="moved">The number each effect has in the hotel, by Habbo's.</param>
    public static NitroBundle Renumber(
        NitroBundle bundle,
        string name,
        IReadOnlyDictionary<int, int> moved
    ) => moved.Count == 0 ? bundle : Rename(bundle, name, moved, everywhere: true);

    /// <summary>
    /// A library of the hotel's own as another effect: its animation is named for
    /// <paramref name="number"/>. When it carries pictures of the number it had, they and what
    /// names them are renamed too; when it carries none, the pictures it names are another
    /// library's and keep their names. The same bundle when it is that effect already, or no
    /// numbered effect.
    /// </summary>
    public static NitroBundle RenumberOwn(NitroBundle bundle, string name, int number)
    {
        if (Read(bundle, name) is not { } had || had == number)
            return bundle;

        var carried = NitroPictureNames
            .Of(bundle, name)
            .Any(x => Token().Matches(x).Any(y => NumberOf(y) == had));

        return Rename(bundle, name, new Dictionary<int, int> { [had] = number }, carried);
    }

    private static NitroBundle Rename(
        NitroBundle bundle,
        string name,
        IReadOnlyDictionary<int, int> moved,
        bool everywhere
    ) =>
        NitroPictureNames.Rename(
            bundle,
            name,
            everywhere ? x => Renamed(x, name, moved) : x => x,
            data => RenameAnimations(data, moved, everywhere)
        );

    private static bool RenameAnimations(
        JsonObject data,
        IReadOnlyDictionary<int, int> moved,
        bool everywhere
    )
    {
        if (data[ANIMATIONS] is not JsonArray animations)
            return false;

        var changed = false;

        foreach (var animation in animations.OfType<JsonObject>())
        {
            if (NumberOf(animation) is { } number && moved.TryGetValue(number, out var to))
            {
                animation[NAME] = ANIMATION_PREFIX + to.ToString(CultureInfo.InvariantCulture);
                changed = true;
            }

            if (everywhere)
                changed |= RenameNaming(animation, moved);
        }

        return changed;
    }

    /// <summary>Renames the numbers in every naming field under the node, however deep.</summary>
    private static bool RenameNaming(JsonNode node, IReadOnlyDictionary<int, int> moved)
    {
        var changed = false;

        switch (node)
        {
            case JsonArray list:
                foreach (var item in list)
                    if (item is JsonObject or JsonArray)
                        changed |= RenameNaming(item, moved);

                break;
            case JsonObject table:
                foreach (var (key, value) in table.ToList())
                {
                    if (value is JsonObject or JsonArray)
                    {
                        changed |= RenameNaming(value, moved);

                        continue;
                    }

                    if (
                        !NAMING.Contains(key)
                        || value is not JsonValue text
                        || !text.TryGetValue<string>(out var had)
                        || Renamed(had, moved) is not { } to
                        || to == had
                    )
                        continue;

                    table[key] = to;
                    changed = true;
                }

                break;
        }

        return changed;
    }

    /// <summary>
    /// A picture's name with the moved numbers in it renamed. A sheet may name a frame with the
    /// library's own name in front, which is no part of the picture's name and is left as it is.
    /// </summary>
    private static string Renamed(string name, string library, IReadOnlyDictionary<int, int> moved)
    {
        var prefix = $"{library}_";

        return name.StartsWith(prefix, StringComparison.Ordinal)
            ? prefix + Renamed(name[prefix.Length..], moved)
            : Renamed(name, moved);
    }

    private static string Renamed(string name, IReadOnlyDictionary<int, int> moved) =>
        Token()
            .Replace(name, x =>
                moved.TryGetValue(NumberOf(x), out var to)
                    ? TOKEN_PREFIX + to.ToString(CultureInfo.InvariantCulture)
                    : x.Value
            );

    private static int NumberOf(Match token) =>
        int.Parse(token.Groups[1].ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture);

    private static int? NumberOf(JsonObject animation) =>
        animation[NAME] is JsonValue value
        && value.TryGetValue<string>(out var name)
        && name.StartsWith(ANIMATION_PREFIX, StringComparison.Ordinal)
        && int.TryParse(
            name.AsSpan(ANIMATION_PREFIX.Length),
            NumberStyles.None,
            CultureInfo.InvariantCulture,
            out var number
        )
            ? number
            : null;
}
