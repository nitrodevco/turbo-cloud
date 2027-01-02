namespace Turbo.Primitives.Packs.Enums;

/// <summary>
/// Why an item of a pack is staff's to choose over (<c>docs/packs.md</c>, "What you choose"):
/// the hotel has something else where the pack brings the item, and it was people who made it so.
/// </summary>
public enum PackConflict
{
    /// <summary>Staff changed the row since the pack gave it: the pack's value replaces theirs unless they choose to keep it.</summary>
    StaffChanged = 0,

    /// <summary>The hotel has a row of its own under the item's key: it stays unless staff choose the pack's.</summary>
    HotelsOwn = 1,

    /// <summary>Staff deleted the row the pack gave: it stays deleted unless they choose to have it back.</summary>
    StaffRemoved = 2,
}
