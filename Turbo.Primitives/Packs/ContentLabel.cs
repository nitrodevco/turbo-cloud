namespace Turbo.Primitives.Packs;

/// <summary>
/// What staff who choose the rows of a new pack are shown of one beside its key: what it is
/// called, and the key of the row of its section it is under (a catalog page's parent), so the
/// section can be shown as a tree. Null for a row that has neither.
/// </summary>
public sealed record ContentLabel(string? Name, string? Parent = null)
{
    public static readonly ContentLabel None = new(null, null);
}
