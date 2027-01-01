namespace Turbo.Players.Configuration;

/// <summary>
/// Several avatars for one person, which client build 153 makes and switches between without
/// logging out. Read by <c>PlayerAvatarService</c>.
/// </summary>
public class AvatarsConfig
{
    /// <summary>
    /// Whether players may have more than one avatar. Off, the client shows no button for it and
    /// nobody makes or switches to one; avatars already made stay players like any other.
    /// </summary>
    public bool Enabled { get; init; } = true;

    /// <summary>
    /// The most avatars an account may have, the one it began with among them. Lowering it takes
    /// none away.
    /// </summary>
    public int MaxPerAccount { get; init; } = 5;

    /// <summary>Minutes the login ticket a switch is answered with works for; it works once.</summary>
    public int TicketMinutes { get; init; } = 5;
}
