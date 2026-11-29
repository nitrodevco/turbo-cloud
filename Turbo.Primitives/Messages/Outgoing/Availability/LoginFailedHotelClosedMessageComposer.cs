using Orleans;
using Turbo.Primitives.Networking;

namespace Turbo.Primitives.Messages.Outgoing.Availability;

/// <summary>
/// A login refused because the hotel is closed, in place of the login's answer; the connection
/// is closed after it. The client says it was disconnected and that the hotel opens again at the
/// time given, in the hotel's own clock (<c>opening.hours.disconnected</c>, Flash
/// <c>HabboAlertDialogManager.handleLoginFailedHotelClosedMessage</c>).
/// </summary>
[GenerateSerializer, Immutable]
public sealed record LoginFailedHotelClosedMessageComposer : IComposer
{
    [Id(0)]
    public required int OpenHour { get; init; }

    [Id(1)]
    public required int OpenMinute { get; init; }
}
