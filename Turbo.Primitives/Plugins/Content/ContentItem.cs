namespace Turbo.Primitives.Plugins.Content;

/// <summary>
/// One item of a pack's section: its key in that section, and its value as the section writes
/// it (JSON, with the section's defaults filled in). Two items with equal values are equal.
/// </summary>
public sealed record ContentItem(string Key, string Value);
