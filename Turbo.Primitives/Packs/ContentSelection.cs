using System.Collections.Immutable;

namespace Turbo.Primitives.Packs;

/// <summary>
/// The rows of one section to put into a new pack: those under <see cref="Keys"/>, or every
/// row the section holds when it is null. A section that does not list its rows (rooms) is given
/// the ids the hotel knows them by, and never null.
/// </summary>
public sealed record ContentSelection(string Section, ImmutableArray<string>? Keys);
