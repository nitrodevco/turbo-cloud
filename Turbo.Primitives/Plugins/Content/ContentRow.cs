namespace Turbo.Primitives.Plugins.Content;

/// <summary>
/// One row of the hotel as a pack would hold it: the key a pack names it by, the id the hotel
/// knows it by, and its value in the shape of a <see cref="ContentItem"/>.
/// </summary>
public sealed record ContentRow(string Key, string TargetId, string Value);
