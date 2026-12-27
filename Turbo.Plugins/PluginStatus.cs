using System;
using System.Collections.Immutable;
using Turbo.Contracts.Plugins;
using Turbo.Primitives.Plugins;

namespace Turbo.Plugins;

/// <summary>How one plugin found on disk stands, as of the last scan or action on it.</summary>
internal sealed record PluginStatus(
    PluginManifest Manifest,
    string Folder,
    PluginStateType State,
    string? Error,
    ImmutableArray<string> Migrations,
    DateTime? LoadedAtUtc,
    // The version on disk whose code starts as the server restarts (a plugin with grains); the
    // manifest above is then the running version's, when one runs.
    string? WaitingVersion = null
);
