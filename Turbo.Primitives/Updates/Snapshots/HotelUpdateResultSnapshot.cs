using System;
using Turbo.Primitives.Updates.Enums;

namespace Turbo.Primitives.Updates.Snapshots;

/// <summary>How the last update ended, and what it wrote (<see cref="IHotelUpdates.LogAsync"/>).</summary>
public sealed record HotelUpdateResultSnapshot(
    HotelUpdatePart Part,
    HotelUpdateOutcome Outcome,
    DateTime At,
    string By,
    string Message,
    string Log
);
