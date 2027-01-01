using System;

namespace Turbo.Primitives.Updates.Snapshots;

/// <summary>
/// Whether the hotel updates by itself, and when: <see cref="At"/> a time of day on the server's clock, or as
/// soon as there is something new when null.
/// </summary>
public sealed record HotelUpdateAutomaticSnapshot(bool Enabled, TimeOnly? At);
