namespace Turbo.Primitives.Gamedata.Snapshots;

/// <summary>A piece of clothing to save: its record's fields as JSON, and what a pack calls it.</summary>
/// <param name="Data">The record. One that names no <c>id</c> is a new piece.</param>
/// <param name="Name">
/// The piece's name (<c>figure_sets.name</c>); null leaves it as it is, and names a new piece for
/// the bundle it is drawn from.
/// </param>
public sealed record FigurePieceDraft(string Data, string? Name = null);
