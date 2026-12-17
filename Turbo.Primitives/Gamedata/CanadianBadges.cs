using System;

namespace Turbo.Primitives.Gamedata;

/// <summary>
/// The badges of Habbo's closed Canadian hotel, whose code ends in <c>_HHCA</c>. Habbo's texts
/// still name them; the hotel has nothing to do with them: none is synced, uploaded, kept as a
/// record or listed as missing.
/// </summary>
public static class CanadianBadges
{
    private const string SUFFIX = "_HHCA";
    private const string FILE_SUFFIX = SUFFIX + ".gif";

    public static bool IsCode(string code) =>
        code.EndsWith(SUFFIX, StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether a file name, or an address, is of such a badge's picture.</summary>
    public static bool IsPicture(string file) =>
        file.EndsWith(FILE_SUFFIX, StringComparison.OrdinalIgnoreCase);
}
