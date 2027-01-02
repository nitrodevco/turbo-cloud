namespace Turbo.Primitives.Gamedata.Snapshots;

/// <summary>
/// A part a new piece is to have: one its bundle draws, by the type and number the bundle's file
/// names it by, and which of the piece's colours it takes (0 for none).
/// </summary>
public sealed record ClothingPartDraft(string Type, int Number, int Color);
