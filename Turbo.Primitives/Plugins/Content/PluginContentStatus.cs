using System.Collections.Immutable;

namespace Turbo.Primitives.Plugins.Content;

/// <summary>
/// How a plugin's content stands in the hotel: the <see cref="Ledger"/> (each item under what it
/// last became; its version is the one whose content was last installed, null when none was),
/// the sections the plugin's folder <see cref="Brings"/> now, and the plugin's
/// <see cref="Version"/> on disk. A plugin that brings sections and whose versions differ has
/// content the hotel has not taken in.
/// </summary>
public sealed record PluginContentStatus(
    PluginContentReport Ledger,
    ImmutableArray<string> Brings,
    string? Version
);
