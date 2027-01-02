using System;
using System.Collections.Immutable;
using Turbo.Primitives.Packs.Enums;

namespace Turbo.Primitives.Packs;

/// <summary>
/// A pack the hotel has. <see cref="Manifest"/> is of the files the server keeps, and
/// <see cref="InstalledVersion"/> the version whose install last came to its end: another one,
/// or null, when a section failed. Without its files (<see cref="HasFiles"/>) what waits stays
/// waiting until the pack is uploaded again. <see cref="Counts"/> is how many of its items the
/// ledger has in each state.
/// </summary>
public sealed record InstalledPack(
    PackManifest Manifest,
    string? InstalledVersion,
    bool HasFiles,
    ImmutableDictionary<PackItemState, int> Counts,
    DateTime InstalledAt
);
