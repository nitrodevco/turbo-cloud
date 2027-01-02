using System.Collections.Immutable;

namespace Turbo.Primitives.Packs;

/// <summary>
/// The rows of a section to read: those under <see cref="Keys"/>, as a pack names them, and
/// those with <see cref="TargetIds"/>, as the hotel's ledger remembers the rows a pack gave.
/// A row named both ways is answered once.
/// </summary>
public sealed record ContentLookup(ImmutableArray<string> Keys, ImmutableArray<string> TargetIds);
