using System.Threading;
using System.Threading.Tasks;
using Orleans;
using Turbo.Primitives.Guilds.Enums;
using Turbo.Primitives.Guilds.Snapshots;
using Turbo.Primitives.Players;

namespace Turbo.Primitives.Guilds.Grains;

/// <summary>
/// One player's open group invitations, and how many they have sent lately. Every change to an
/// invitation goes through the grain of the player it is for, which also tells their client.
///
/// Group grains and the messenger call this grain, so it awaits neither a group nor a messenger
/// method that is not interleaved.
/// </summary>
public interface IPlayerGuildInvitationGrain : IGrainWithIntegerKey
{
    /// <summary>
    /// Takes an invitation the group allows, unless the player's blocks, settings or the hotel's
    /// limits refuse it, and shows it to them.
    /// </summary>
    public Task<GuildInvitationResultType> AddAsync(
        GuildInvitationRequestSnapshot request,
        CancellationToken ct
    );

    /// <summary>The open invitation with this id, or null when the player has none such.</summary>
    public Task<GuildInvitationSnapshot?> GetAsync(int invitationId, CancellationToken ct);

    public Task<int> GetCountAsync(CancellationToken ct);

    /// <summary>Pushes how many invitations are open, for the toolbar.</summary>
    public Task SendCountAsync(CancellationToken ct);

    /// <summary>Drops one invitation and tells the player's client. False when it was not open.</summary>
    public Task<bool> RemoveAsync(int invitationId, CancellationToken ct);

    /// <summary>
    /// As <see cref="RemoveAsync"/> for the invitation to this group: the player is in it now, may
    /// not be, or was uninvited by wired.
    /// </summary>
    public Task<bool> RemoveForGuildAsync(GuildId guildId, CancellationToken ct);

    /// <summary>
    /// Drops every invitation this player sent, because one of the two blocked the other.
    /// </summary>
    public Task RemoveFromInviterAsync(PlayerId inviterId, CancellationToken ct);

    /// <summary>Drops every invitation; the client is answered by whoever asked.</summary>
    public Task RemoveAllAsync(CancellationToken ct);

    /// <summary>A group was deleted and its invitations with it; the client is told of this one.</summary>
    public Task OnGuildDeletedAsync(GuildId guildId, int invitationId, CancellationToken ct);

    /// <summary>
    /// Counts an invitation this player is about to send. False when they have sent too many
    /// lately.
    /// </summary>
    public Task<bool> TryCountSentAsync(CancellationToken ct);
}
