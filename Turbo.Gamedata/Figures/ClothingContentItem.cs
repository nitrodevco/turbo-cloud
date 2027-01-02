using System.Collections.Generic;

namespace Turbo.Gamedata.Figures;

/// <summary>
/// One piece of clothing as a pack holds it (<c>content/clothing.json</c>): what the pack calls
/// it, its kind, whom it is for, who may wear it, the layers hidden while it is worn, and its
/// parts in the order they are drawn. Nothing in it is a number of a hotel's.
/// </summary>
internal sealed record ClothingContentItem
{
    /// <summary>For anyone; for the club; only for who owns it, as a clothing furni gives it.</summary>
    public const string EVERYONE = "everyone";
    public const string CLUB = "club";
    public const string OWNED = "owned";

    /// <summary>The piece's name in the pack, and on the hotel (<c>figure_sets.name</c>).</summary>
    public string? Key { get; init; }

    /// <summary>The kind of clothing (<c>cc</c>, <c>ha</c>).</summary>
    public string? Type { get; init; }

    /// <summary><c>M</c>, <c>F</c> or <c>U</c>; for anyone when left out.</summary>
    public string? Gender { get; init; }

    /// <summary><see cref="EVERYONE"/> when left out.</summary>
    public string? Access { get; init; }

    /// <summary>The club level it takes, for what the club may wear: the first when left out.</summary>
    public int? Club { get; init; }

    /// <summary>Whether the client's picker shows it; left out when it does.</summary>
    public bool? Selectable { get; init; }

    /// <summary>Whether a new look may be given it; left out when it may not.</summary>
    public bool? Preselectable { get; init; }

    /// <summary>The part types hidden while it is worn.</summary>
    public IReadOnlyList<string>? Hides { get; init; }

    public IReadOnlyList<ClothingContentPart>? Parts { get; init; }
}
