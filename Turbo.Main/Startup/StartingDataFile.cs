namespace Turbo.Main.Startup;

/// <summary>
/// One file of what a new hotel starts with: its name without the extension, and what its first
/// lines say: what it holds, and whether a hotel can do without.
/// </summary>
internal sealed record StartingDataFile(string Name, string About, bool Optional, string Path);
