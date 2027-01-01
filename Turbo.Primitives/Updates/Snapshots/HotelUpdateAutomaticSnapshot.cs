using System;
using System.Collections.Immutable;
using Turbo.Primitives.Updates.Enums;

namespace Turbo.Primitives.Updates.Snapshots;

/// <summary>
/// The parts that update by themselves, and when: <see cref="At"/> a time of day on the server's clock, or as
/// soon as there is something new when null.
/// </summary>
public sealed record HotelUpdateAutomaticSnapshot(
    ImmutableArray<HotelUpdatePart> Parts,
    TimeOnly? At
);
