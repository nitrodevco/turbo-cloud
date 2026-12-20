using System.Collections.Immutable;

namespace Turbo.Primitives.Plugins.Content;

/// <summary>
/// The rows of one section to put into a new plugin: those under <see cref="Keys"/>, or every
/// row the section holds when it is null.
/// </summary>
public sealed record ContentSelection(string Section, ImmutableArray<string>? Keys);
