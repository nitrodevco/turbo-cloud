using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Turbo.Primitives.Furniture;

/// <summary>
/// The furni whose <c>customparams</c> name avatar effects, by the logic that reads them, and
/// where in them an effect's number is:
/// <list type="bullet">
/// <item><c>effect_area</c>, <c>effect_area_directional</c>, <c>effect_box</c>,
/// <c>effect_provider</c>, <c>effect_tile</c>, <c>effect_trap</c>: the first field
/// (<c>fxbox_fx116</c> "116", a trap's "163,3000").</item>
/// <item><c>tag_field</c>: the four before the game's number (<c>es_skating_ice</c>
/// "38,39,45,46,1").</item>
/// <item><c>pet_saddle</c>: the last of its five, separated by spaces (<c>horse_saddle1</c>
/// "15 4 10 0 103").</item>
/// <item><c>totem_planet</c>: what each combination gives, after its <c>=</c>
/// ("(2,5,2=23),(7,10,0=24)").</item>
/// </list>
/// Habbo's furni data names Habbo's numbers. Where the hotel knows one of Habbo's effects by
/// another, an import reads these in the hotel's numbers (<see cref="InHotelNumbers"/>), for
/// each furni whose classname the stock table gives one of these logics. A pack names the hotel's
/// own effects there, in braces (<see cref="Write"/>). A reader of one of these params that
/// changes says so here, and so does a new logic that reads an effect from its params.
/// </summary>
public static partial class EffectCustomParams
{
    private static readonly FrozenDictionary<
        string,
        Func<string, Func<string, string>, string>
    > READERS = new Dictionary<string, Func<string, Func<string, string>, string>>
    {
        ["effect_area"] = (given, write) => Fields(given, write, ',', [0], null),
        ["effect_area_directional"] = (given, write) => Fields(given, write, ',', [0], null),
        ["effect_box"] = (given, write) => Fields(given, write, ',', [0], null),
        ["effect_provider"] = (given, write) => Fields(given, write, ',', [0], null),
        ["effect_tile"] = (given, write) => Fields(given, write, ',', [0], null),
        ["effect_trap"] = (given, write) => Fields(given, write, ',', [0], null),
        ["tag_field"] = (given, write) => Fields(given, write, ',', [0, 1, 2, 3], 5),
        ["pet_saddle"] = (given, write) => Fields(given, write, ' ', [4], 5),
        ["totem_planet"] = Combinations,
    }.ToFrozenDictionary();

    /// <summary>Whether a furni of this logic names effects in its params.</summary>
    public static bool Names(string? logic) => logic is not null && READERS.ContainsKey(logic);

    /// <summary>
    /// The params with each effect named by the hotel's number: those given, the same text,
    /// unless the logic's params name an effect that <paramref name="moved"/> has (Habbo's
    /// number to the hotel's).
    /// </summary>
    public static string? InHotelNumbers(
        string? logic,
        string? customParams,
        IReadOnlyDictionary<int, int> moved
    ) =>
        moved.Count == 0
            ? customParams
            : Write(logic, customParams, field =>
                int.TryParse(field, NumberStyles.None, CultureInfo.InvariantCulture, out var effect)
                && moved.TryGetValue(effect, out var ours)
                    ? ours.ToString(CultureInfo.InvariantCulture)
                    : field
            );

    /// <summary>
    /// The params with each effect written as <paramref name="write"/> says, which is given what
    /// stands there: its number, or its name in braces. Those given, the same text, when nothing
    /// is written otherwise.
    /// </summary>
    public static string? Write(string? logic, string? customParams, Func<string, string> write) =>
        string.IsNullOrEmpty(customParams)
        || logic is null
        || !READERS.TryGetValue(logic, out var reader)
            ? customParams
            : reader(customParams, write);

    /// <param name="count">How many fields the params have, when their reader takes only that many.</param>
    private static string Fields(
        string given,
        Func<string, string> write,
        char separator,
        int[] effects,
        int? count
    )
    {
        var fields = given.Split(separator);

        if (count is { } wanted && fields.Length != wanted)
            return given;

        var changed = false;

        foreach (var at in effects)
        {
            if (at >= fields.Length)
                continue;

            var effect = fields[at].Trim();
            var written = write(effect);

            if (written == effect)
                continue;

            fields[at] = written;
            changed = true;
        }

        return changed ? string.Join(separator, fields) : given;
    }

    private static string Combinations(string given, Func<string, string> write)
    {
        var changed = false;
        var ours = Combination()
            .Replace(given, match =>
            {
                var effect = match.Groups["fx"];

                var written = write(effect.Value);

                if (written == effect.Value)
                    return match.Value;

                changed = true;

                return string.Concat(
                    match.Value.AsSpan(0, effect.Index - match.Index),
                    written,
                    match.Value.AsSpan(effect.Index - match.Index + effect.Length)
                );
            });

        return changed ? ours : given;
    }

    // (legs,head,planet=effect), as the totem planet's logic reads a combination, the effect a number or a pack's name.
    [GeneratedRegex(
        @"\(\s*[0-9]{1,6}\s*,\s*[0-9]{1,6}\s*,\s*[0-9]{1,6}\s*=\s*(?<fx>[0-9]{1,6}|\{[^{}]*\})\s*\)",
        RegexOptions.CultureInvariant
    )]
    private static partial Regex Combination();
}
