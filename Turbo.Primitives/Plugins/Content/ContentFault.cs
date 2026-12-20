namespace Turbo.Primitives.Plugins.Content;

/// <summary>
/// An item of a pack that could not be read, or its whole file: <see cref="Item"/> is what the
/// pack calls it (its key, or its place in the file), <see cref="Why"/> what is wrong with it.
/// </summary>
public sealed record ContentFault(string Item, string Why);
