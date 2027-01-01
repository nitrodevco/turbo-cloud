using Turbo.Primitives.Players.Enums;

namespace Turbo.Primitives.Players.Avatars;

/// <summary>
/// Whether a player may go on as another avatar of their account, and the login ticket they do it
/// with; the ticket is empty unless the status is <see cref="SwitchAvatarStatusType.Ok"/>.
/// </summary>
public sealed record AvatarSwitch(SwitchAvatarStatusType Status, string Ticket)
{
    public static AvatarSwitch To(string ticket) => new(SwitchAvatarStatusType.Ok, ticket);

    public static AvatarSwitch Refused(SwitchAvatarStatusType status) => new(status, string.Empty);

    /// <summary>Leaves the ticket out: it logs in as the avatar.</summary>
    public override string ToString() => $"AvatarSwitch {{ Status = {Status} }}";
}
