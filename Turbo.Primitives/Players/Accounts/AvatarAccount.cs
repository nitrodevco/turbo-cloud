namespace Turbo.Primitives.Players.Accounts;

/// <summary>
/// The account a new player is another avatar of: the player it began with, and the most avatars
/// it may have, that one among them.
/// </summary>
public sealed record AvatarAccount(PlayerId FirstPlayer, int MaxAvatars);
