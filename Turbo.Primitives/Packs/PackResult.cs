namespace Turbo.Primitives.Packs;

/// <summary>
/// What installing a pack did, or what its plan says it would. <see cref="Pack"/> is null for a
/// package that is no pack; <see cref="Replaces"/> is the version of the pack the hotel had,
/// null for one it did not know; <see cref="Report"/> is what became of each item, null when
/// nothing was looked at.
/// </summary>
public sealed record PackResult(
    bool Ok,
    string Message,
    PackManifest? Pack = null,
    string? Replaces = null,
    PackReport? Report = null
);
