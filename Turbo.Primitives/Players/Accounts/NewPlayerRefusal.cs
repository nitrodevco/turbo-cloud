namespace Turbo.Primitives.Players.Accounts;

/// <summary>What about a new player was refused, for a caller that answers with a code.</summary>
public enum NewPlayerRefusal
{
    /// <summary>Nothing of their own: a registration policy, or the player was made.</summary>
    None,

    /// <summary>The name: against the rules, the hotel's filter, or taken.</summary>
    Name,
    Motto,
    Figure,

    /// <summary>The account has every avatar it may have.</summary>
    AccountFull,
}
