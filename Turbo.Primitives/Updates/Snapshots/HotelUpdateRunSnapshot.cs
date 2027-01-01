using System;
using Turbo.Primitives.Updates.Enums;

namespace Turbo.Primitives.Updates.Snapshots;

/// <summary>
/// The update under way: what it does now, since when, and the staff member who asked for it, if anyone did.
/// <see cref="Log"/> names what it has written so far (<see cref="IHotelUpdates.LogAsync"/>).
/// </summary>
public sealed record HotelUpdateRunSnapshot(
    HotelUpdateStep Step,
    DateTime Since,
    string By,
    string Log
);
