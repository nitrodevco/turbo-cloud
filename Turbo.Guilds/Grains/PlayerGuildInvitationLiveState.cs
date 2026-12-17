using System;
using System.Collections.Generic;
using Turbo.Primitives.Players;

namespace Turbo.Guilds.Grains;

/// <summary>
/// Whose invitations they are and at what rates. The rates are only held in memory: a grain collected for being idle
/// starts counting again, by when the windows are mostly over.
/// </summary>
internal sealed class PlayerGuildInvitationLiveState
{
    /// <summary>Whose invitations these are (the grain key).</summary>
    public required PlayerId PlayerId { get; init; }

    /// <summary>When the invitations this player sent lately went out, oldest first.</summary>
    public Queue<DateTime> SentAt { get; } = [];

    /// <summary>When wired invited this player lately, oldest first.</summary>
    public Queue<DateTime> InvitedByWiredAt { get; } = [];
}
