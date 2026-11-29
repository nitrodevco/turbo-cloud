using System;

namespace Turbo.Primitives.Availability;

/// <summary>
/// What the hotel is doing about being open, and when it next changes. A shutdown with
/// <see cref="Restart"/> is a restart: the process ends with the restart exit code, for the host
/// to start it again. <see cref="NoticeLink"/> is where its countdown notice links to, when the
/// one who started it named somewhere; otherwise the hotel's default for the kind.
/// <see cref="ReopensAtUtc"/> is when a maintenance, scheduled or begun, is said to end: what the
/// client's opening hours alerts name. Nothing opens the hotel then; ending the maintenance does.
/// </summary>
public sealed record HotelAvailabilitySnapshot(
    HotelAvailabilityPhase Phase,
    DateTime? AtUtc,
    string Reason,
    bool Restart = false,
    string NoticeLink = "",
    DateTime? ReopensAtUtc = null
)
{
    public static HotelAvailabilitySnapshot Open { get; } =
        new(HotelAvailabilityPhase.Open, null, "");

    /// <summary>Whether a player without the bypass node is turned away at login.</summary>
    public bool BlocksLogin =>
        Phase is HotelAvailabilityPhase.Maintenance or HotelAvailabilityPhase.ShuttingDown;
}
