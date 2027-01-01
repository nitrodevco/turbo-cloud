using System;

namespace Turbo.Primitives.Players.Enums;

/// <summary>What became of switching to another avatar of the account.</summary>
public enum SwitchAvatarStatusType
{
    Ok = 0,

    /// <summary>The hotel has it off, or the player may not use it (safety locked).</summary>
    NotAvailable = 1,

    /// <summary>No other avatar of the player's account has that id.</summary>
    NotFound = 2,

    /// <summary>The avatar is banned, and would be turned away at login.</summary>
    Banned = 3,
}

public static class SwitchAvatarStatusTypeExtensions
{
    /// <summary>The status on the wire: the client knows "OK", and fails alike on any other.</summary>
    public static string ToLegacyString(this SwitchAvatarStatusType status) =>
        status switch
        {
            SwitchAvatarStatusType.Ok => "OK",
            SwitchAvatarStatusType.NotAvailable => "NOT_AVAILABLE",
            SwitchAvatarStatusType.NotFound => "NOT_FOUND",
            SwitchAvatarStatusType.Banned => "BANNED",
            _ => throw new ArgumentOutOfRangeException(nameof(status), status, null),
        };
}
