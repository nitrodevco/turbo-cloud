namespace Turbo.Primitives.Plugins.Content;

/// <summary>
/// One item to write: added when <see cref="TargetId"/> is null, or else written over the row
/// with that id.
/// </summary>
public sealed record ContentWrite(string Key, string Value, string? TargetId);
