namespace Turbo.Tests.Support;

/// <summary>
/// A note in a pack's <see cref="NotesContentSection"/>: its name (its key), its text, and what
/// the hotel must have before the note is written.
/// </summary>
internal sealed record NoteContentItem(string? Name, string? Text, string? Needs);
