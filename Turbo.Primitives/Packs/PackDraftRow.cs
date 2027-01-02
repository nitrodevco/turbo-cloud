namespace Turbo.Primitives.Packs;

/// <summary>
/// One row of a new pack. <see cref="For"/> is what the row is in the pack for, by what staff know
/// it as: the first of its rows that names this one, or null for a row staff chose.
/// </summary>
public sealed record PackDraftRow(ContentRow Row, ContentLabel Label, string? For);
