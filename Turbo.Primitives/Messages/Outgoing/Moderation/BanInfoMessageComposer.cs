using Orleans;
using Turbo.Primitives.Networking;

namespace Turbo.Primitives.Messages.Outgoing.Moderation;

/// <summary>
/// Why a player may not log in and until when, shown in an alert of its own
/// (<c>HabboAlertDialogManager.handleBanInfoMessage</c>).
/// </summary>
[GenerateSerializer, Immutable]
public sealed record BanInfoMessageComposer : IComposer
{
    /// <summary>The <see cref="SecondsLeft"/> of a ban that does not end.</summary>
    public const int NO_END = -1;

    /// <summary>Where the client puts the ban's end in <see cref="Text"/>, in the player's own time.</summary>
    public const string EXPIRY_DATE = "{expiryDate}";

    [Id(0)]
    public required string Reason { get; init; }

    [Id(1)]
    public required int SecondsLeft { get; init; }

    /// <summary>
    /// The whole alert in the hotel's own words; empty for the client's, which are its
    /// <c>login.banned.until</c> and <c>login.banned.reason</c> over the end and the reason.
    /// </summary>
    [Id(2)]
    public required string Text { get; init; }
}
