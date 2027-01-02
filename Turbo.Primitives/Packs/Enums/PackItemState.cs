namespace Turbo.Primitives.Packs.Enums;

/// <summary>
/// What the hotel's ledger says of one item of a pack between installs
/// (<c>docs/packs.md</c>, "The ledger").
/// </summary>
public enum PackItemState
{
    /// <summary>The pack wrote the row: a later version's value is written over it.</summary>
    Given = 0,

    /// <summary>The hotel had the row already, equal to the pack's or replaced by it as staff chose: it follows the pack too, and is never deleted for leaving it.</summary>
    Adopted = 1,

    /// <summary>The hotel has a row of its own under the item's key, with another value.</summary>
    Kept = 2,

    /// <summary>Something the item names is missing; it is written once the hotel has it.</summary>
    Waiting = 3,

    /// <summary>The hotel's editor refused the item, with why.</summary>
    Refused = 4,

    /// <summary>The pack gave the row and staff removed it: it stays removed.</summary>
    Removed = 5,
}
