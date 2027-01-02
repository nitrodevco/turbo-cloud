using System;
using System.Collections.Generic;
using System.Linq;

namespace Turbo.Primitives.Achievements;

/// <summary>
/// How the client reads an achievement badge code for its texts: the base is the code without
/// its trailing digits (<c>ACH_Login3</c> is <c>ACH_Login</c>). Which badges are levels of one
/// achievement is that achievement's own list of codes, not this base: Habbo's
/// <c>ACH_Profile1</c> and <c>ACH_Profile2</c> share a base but are two achievements.
/// </summary>
public static class AchievementBadgeCodes
{
    /// <summary>What the key of the text that names a badge starts with; the badge's code follows.</summary>
    public const string NAME_KEY = "badge_name_";

    /// <summary>What the key of the text that says what a badge is for starts with; the badge's code follows.</summary>
    public const string DESCRIPTION_KEY = "badge_desc_";

    /// <summary>The keys of the texts a badge may have: its name and what it is for, by its own code and by the one its levels share.</summary>
    public static IEnumerable<string> TextKeysOf(string code) =>
        new[] { code, BaseOf(code) }
            .Distinct(StringComparer.Ordinal)
            .SelectMany(x => new[] { NAME_KEY + x, DESCRIPTION_KEY + x });

    /// <summary>The code without its trailing level number; the code itself when it has none.</summary>
    public static string BaseOf(string code) => code[..LevelStart(code)];

    private static int LevelStart(string code)
    {
        var start = code.Length;
        while (start > 0 && char.IsAsciiDigit(code[start - 1]))
            start--;
        return start;
    }
}
