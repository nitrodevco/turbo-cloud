using Turbo.Primitives.Packs.Enums;

namespace Turbo.Packs.Installing;

/// <summary>
/// What the rules decide for one item (<see cref="PackRules.Decide"/>): what the install
/// reports when it goes as decided, whether the section is to <see cref="Write"/> the item, the
/// hotel's row it is about (the row to write over, or the row it is; null for one to add), why,
/// for an item left as it is, and how the hotel differed, where that was staff's to choose over.
/// </summary>
internal readonly record struct PackDecision(
    PackOutcome Outcome,
    bool Write,
    string? TargetId,
    string? Reason,
    PackConflict? Conflict = null
);
