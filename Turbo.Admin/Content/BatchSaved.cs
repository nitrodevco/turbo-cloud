using System;

namespace Turbo.Admin.Content;

/// <summary>
/// What became of one item of a batch an editor saved or removed: the row's id (0 for a row a
/// dry run would add), why the editor refused it, or <see cref="Gone"/> when the row to change
/// or remove was not there.
/// </summary>
public sealed record BatchSaved(int Id, string? Refusal, bool Gone = false)
{
    public bool Done => Refusal is null && !Gone;

    /// <summary>The row's id; a refusal throws <see cref="ArgumentException"/> with why, as saving one row does.</summary>
    public int Require() => Refusal is { } why ? throw new ArgumentException(why) : Id;
}
