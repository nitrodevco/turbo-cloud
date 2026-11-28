namespace Turbo.Players.Configuration;

/// <summary>
/// The paid name change of client build 116: an established player choosing a new name, from the
/// avatar editor or their profile. Read by <c>PlayerNameChangeService</c> and the player grain,
/// which keeps the rules; the client is told them in the offer it is sent.
/// </summary>
public class NameChangeConfig
{
    /// <summary>
    /// Whether players may change their name at all. Off, the offer is not sent and the client
    /// says changes are unavailable.
    /// </summary>
    public bool Enabled { get; init; } = true;

    /// <summary>Credits a change costs; 0 for none.</summary>
    public int CreditsPrice { get; init; } = 0;

    /// <summary>Activity points of <see cref="ActivityPointType"/> a change costs; 0 for none.</summary>
    public int ActivityPointsPrice { get; init; } = 0;

    /// <summary>
    /// The activity point type <see cref="ActivityPointsPrice"/> is charged in; 5, diamonds, as
    /// Habbo charges ("You didn't lose any credits or diamonds").
    /// </summary>
    public int ActivityPointType { get; init; } = 5;

    /// <summary>Days a player waits after one change before the next; 0 for no wait.</summary>
    public int CooldownDays { get; init; } = 30;

    /// <summary>
    /// How many old names a player may keep reserved, Habbo's "up to three of your old names". The
    /// client refuses a change while that many are kept, until one is released; 0 keeps any number.
    /// </summary>
    public int ReservedNamesLimit { get; init; } = 3;
}
