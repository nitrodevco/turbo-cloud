namespace Turbo.Primitives.Players.Avatars;

/// <summary>
/// Another avatar a player asks for, as the client sent it: its name, <c>M</c> or <c>F</c>, its
/// look, and whether anyone may open its profile.
/// </summary>
public sealed record NewAvatar(string Name, string Gender, string Figure, bool IsProfilePublic);
