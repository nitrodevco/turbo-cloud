namespace Turbo.Primitives.Updates.Enums;

/// <summary>What the updater brings to a newer version on its own.</summary>
public enum HotelUpdatePart
{
    /// <summary>The server, the admin panel and the website, which are one version together.</summary>
    Hotel,

    /// <summary>The game client.</summary>
    Client,

    /// <summary>The imager, which draws avatars and badges.</summary>
    Imager,
}
