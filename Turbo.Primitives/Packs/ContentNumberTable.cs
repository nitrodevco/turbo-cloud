using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Turbo.Primitives.Packs;

/// <summary>
/// One kind of thing the hotel numbers, by what a pack calls it: one of the hotel's own by its
/// name in braces (<c>{neon-jacket}</c>), and one of Habbo's by Habbo's number, which the hotel
/// may know it by another than.
/// </summary>
public sealed class ContentNumberTable
{
    public static readonly ContentNumberTable Empty = new([], []);

    private const char OPEN = '{';
    private const char CLOSE = '}';

    private readonly Dictionary<int, string> _names;
    private readonly Dictionary<string, int> _numbers;
    private readonly Dictionary<int, int> _ours;
    private readonly Dictionary<int, int> _habbos;

    /// <param name="own">The name of each of the hotel's own by its number.</param>
    /// <param name="moved">The hotel's number for each of Habbo's that has another than Habbo's.</param>
    public ContentNumberTable(Dictionary<int, string> own, Dictionary<int, int> moved)
    {
        _names = own;
        _numbers = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        _ours = moved;
        _habbos = moved.ToDictionary(x => x.Value, x => x.Key);

        foreach (var (number, name) in own.OrderBy(x => x.Key))
            _numbers.TryAdd(name, number);
    }

    /// <summary>The name <paramref name="token"/> holds in braces, in one case; null for any other text.</summary>
    public static string? NameIn(string token) =>
        token.Length > 2 && token[0] == OPEN && token[^1] == CLOSE
            ? token[1..^1].Trim().ToLowerInvariant()
            : null;

    /// <summary>A name as a pack writes it where a number would be.</summary>
    public static string Named(string name) => $"{OPEN}{name.ToLowerInvariant()}{CLOSE}";

    /// <summary>What a pack writes for the hotel's number <paramref name="token"/>; the same text for what is no number.</summary>
    public string ToPack(string token) =>
        !TryNumber(token, out var number) ? token
        : _names.TryGetValue(number, out var name) ? Named(name)
        : _habbos.TryGetValue(number, out var habbos) ? Text(habbos)
        : token;

    /// <summary>
    /// The hotel's number for what a pack writes, as text: null for a name the hotel has nothing
    /// under, the same text for what is neither a name nor a number.
    /// </summary>
    public string? ToHotel(string token) =>
        NameIn(token) is { } name
            ? _numbers.TryGetValue(name, out var own)
                ? Text(own)
                : null
            : TryNumber(token, out var habbos) && _ours.TryGetValue(habbos, out var ours)
                ? Text(ours)
                : token;

    private static bool TryNumber(string token, out int number) =>
        int.TryParse(token, NumberStyles.None, CultureInfo.InvariantCulture, out number);

    private static string Text(int number) => number.ToString(CultureInfo.InvariantCulture);
}
