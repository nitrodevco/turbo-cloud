namespace Turbo.Primitives.Packs.Enums;

/// <summary>What one install, or its plan, does with one item of a pack.</summary>
public enum PackOutcome
{
    /// <summary>Written to the hotel as a new row.</summary>
    Given = 0,

    /// <summary>The hotel has an equal row: recorded as the pack's, nothing written.</summary>
    Adopted = 1,

    /// <summary>The hotel's row differs and was left as it is, as staff chose or by itself (<see cref="PackConflict"/>).</summary>
    Kept = 2,

    /// <summary>Something it names is missing: written once the hotel has it.</summary>
    Waiting = 3,

    /// <summary>The hotel's editor refused it, with why.</summary>
    Refused = 4,

    /// <summary>Staff removed what the pack gave: it stays removed.</summary>
    Removed = 5,

    /// <summary>The hotel's row took the pack's value.</summary>
    Updated = 6,

    /// <summary>The row is as the pack has it: nothing to do.</summary>
    Unchanged = 7,

    /// <summary>The pack no longer has the item whose row it gave: the row stays.</summary>
    Dropped = 8,

    /// <summary>The pack no longer has the item, and its row, still as given, was deleted as the install asked.</summary>
    Pruned = 9,
}
