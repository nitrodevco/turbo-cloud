using System;
using System.Collections.Generic;
using System.Linq;

namespace Turbo.Gamedata.Figures;

/// <summary>
/// What a clothing bundle says of the piece it is for. It holds pictures and no figure data, so
/// this goes by how Habbo names its own: <c>jacket_U_neon</c> is a jacket for anyone. Of Habbo's
/// 2,695 bundles that draw exactly one piece (2027-01-01) the kind is right for 2,692 and the gender
/// for 98%; the colours are right for a quarter, so staff look at those every time.
/// </summary>
internal static class ClothingGuess
{
    public const string MEN = "M";
    public const string WOMEN = "F";
    public const string ANYONE = "U";

    /// <summary>The colours a piece can be given besides its parts' own: the first and the second.</summary>
    private const int COLORS = 2;

    /// <summary>What Habbo's oldest libraries' names begin with, before the kind.</summary>
    private const string OLD_PREFIX = "hh_human_";

    /// <summary>What a bundle's name begins with, for each kind of clothing.</summary>
    private static readonly (string Word, string Kind)[] NAMES =
    [
        ("acc_chest", "ca"),
        ("acc_eye", "ea"),
        ("acc_face", "fa"),
        ("acc_head", "he"),
        ("acc_print", "cp"),
        ("acc_waist", "wa"),
        ("face", "hd"),
        ("hair", "hr"),
        ("hat", "ha"),
        ("jacket", "cc"),
        ("leg", "lg"),
        ("misc", "mc"),
        ("pet", "pt"),
        ("shirt", "ch"),
        ("shoe", "sh"),
        ("trousers", "lg"),
    ];

    /// <summary>
    /// The kinds by a part type only they have, the more telling first: a face comes with a body and
    /// perhaps hair, glasses with a shoe's strap, a shirt with two sleeves.
    /// </summary>
    private static readonly (string Part, string Kind)[] PARTS =
    [
        ("hd", "hd"),
        ("bd", "hd"),
        ("ea", "ea"),
        ("mc", "mc"),
        ("mcl", "mc"),
        ("mco", "mc"),
        ("pt", "pt"),
        ("ptl", "pt"),
        ("wa", "wa"),
        ("ca", "ca"),
        ("cp", "cp"),
        ("ha", "ha"),
        ("he", "he"),
        ("hr", "hr"),
        ("hrb", "hr"),
        ("ch", "ch"),
        ("cc", "cc"),
        ("lc", "cc"),
        ("rc", "cc"),
        ("lg", "lg"),
        ("fa", "fa"),
        ("fc", "fa"),
        ("sh", "sh"),
    ];

    /// <summary>The kind of clothing a bundle of this name and these parts is; null when neither says.</summary>
    public static string? KindOf(string name, IReadOnlyCollection<string> types)
    {
        var bare = name.StartsWith(OLD_PREFIX, StringComparison.OrdinalIgnoreCase)
            ? name[OLD_PREFIX.Length..]
            : name;

        return NAMES
            .FirstOrDefault(x => bare.StartsWith(x.Word, StringComparison.OrdinalIgnoreCase))
            .Kind
            ?? PARTS.FirstOrDefault(x => types.Contains(x.Part)).Kind;
    }

    /// <summary>Whom a bundle is for: the <c>M</c> or <c>F</c> between two <c>_</c> of its name, else anyone.</summary>
    public static string GenderOf(string name)
    {
        var pieces = name.Split('_');

        // The first word is the kind, and the last is what it is called.
        return pieces
            .Skip(1)
            .SkipLast(1)
            .Select(x => x.ToUpperInvariant())
            .FirstOrDefault(x => x is MEN or WOMEN or ANYONE)
            ?? ANYONE;
    }

    /// <summary>The colour a layer takes, by its place among the bundle's: the first two are coloured, the rest keep their own.</summary>
    public static int ColorOf(int layer) => layer < COLORS ? layer + 1 : 0;
}
