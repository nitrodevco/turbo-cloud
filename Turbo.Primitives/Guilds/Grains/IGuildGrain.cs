using System.Collections.Immutable;
using System.Threading;
using System.Threading.Tasks;
using Orleans;
using Orleans.Concurrency;
using Turbo.Primitives.Guilds.Enums;
using Turbo.Primitives.Guilds.Snapshots;
using Turbo.Primitives.Players;
using Turbo.Primitives.Rooms;

namespace Turbo.Primitives.Guilds.Grains;

/// <summary>
/// One group: its identity, its settings and its roster. Everything that changes a group goes
/// through here, so Orleans' single-threading is what keeps two admins acting on the same
/// membership at the same moment from both winning; no lock in this grain does that work.
///
/// The roster is held in memory as ids and ranks. It is bounded by the member limit in
/// <c>GuildConfig</c>, and holding it is what lets a view answer without a query. Names and
/// figures are not part of it — those belong to the players and are resolved when a packet
/// needs them.
///
/// This grain calls no room grain. From phase 5 the room grain asks it for a member's rank on
/// every controller-level check, and grains are not reentrant, so a call in the other direction
/// would deadlock the pair. It does call the guild directory, which never calls back.
///
/// A group that has been deleted, or never existed, activates empty and answers null. Callers
/// check rather than assuming a grain call found something.
/// </summary>
public interface IGuildGrain : IGrainWithIntegerKey
{
    /// <summary>The group itself, or null when there is no such group.</summary>
    public Task<GuildSnapshot?> GetSnapshotAsync(CancellationToken ct);

    /// <summary>
    /// The group as it looks to this viewer, or null when there is no such group. What the
    /// group grain cannot know — the homeroom's name, the owner's name, whether the viewer
    /// wears this badge — is not in it; the caller reads those beside this.
    /// </summary>
    public Task<GuildViewSnapshot?> GetViewAsync(PlayerId viewerId, CancellationToken ct);

    /// <summary>
    /// This player's rank, or null when they have no standing here at all. A pending request and
    /// a block are ranks, not nulls.
    /// </summary>
    public Task<GuildMemberRank?> GetMemberRankAsync(PlayerId playerId, CancellationToken ct);

    /// <summary>Members, not counting pending requests or blocked players.</summary>
    public Task<int> GetMemberCountAsync(CancellationToken ct);

    /// <summary>The group's forum was opened: the group now says it has one, to everyone.</summary>
    public Task OnForumOpenedAsync(CancellationToken ct);

    /// <summary>
    /// The group's current badge as the editor reads it, taken back out of the badge code so
    /// there is only ever one copy of it.
    /// </summary>
    public Task<ImmutableArray<GuildBadgePartSnapshot>> GetBadgePartsAsync(CancellationToken ct);

    /// <summary>
    /// Renames the group. False when the actor may not, or the group is gone. The name is
    /// clamped rather than refused, the way the editor clamps its own field.
    /// </summary>
    public Task<bool> UpdateIdentityAsync(
        PlayerId actorId,
        string name,
        string description,
        CancellationToken ct
    );

    /// <summary>Redraws the badge. Parts the editor was not offered are dropped.</summary>
    public Task<bool> UpdateBadgeAsync(
        PlayerId actorId,
        ImmutableArray<GuildBadgePartSnapshot> badgeParts,
        CancellationToken ct
    );

    /// <summary>Recolours the group, which recolours its furni everywhere it stands.</summary>
    public Task<bool> UpdateColorsAsync(
        PlayerId actorId,
        int primaryColorId,
        int secondaryColorId,
        CancellationToken ct
    );

    /// <summary>
    /// Changes who may join and who may decorate. Only the three types the editor offers are
    /// accepted; the hotel's own two are not a player's to set.
    /// </summary>
    public Task<bool> UpdateSettingsAsync(
        PlayerId actorId,
        GuildType guildType,
        GuildRightsLevel rightsLevel,
        CancellationToken ct
    );

    /// <summary>
    /// Joins, or asks to. Which of the two depends on the group's type, and the result says
    /// which happened so the caller does not have to work it out again.
    /// </summary>
    public Task<GuildJoinResultSnapshot> JoinAsync(PlayerId playerId, CancellationToken ct);

    /// <summary>Takes a pending request into the group.</summary>
    public Task<GuildMemberMgmtResultSnapshot> ApproveRequestAsync(
        PlayerId actorId,
        PlayerId targetId,
        CancellationToken ct
    );

    /// <summary>Turns a pending request down, which drops it entirely.</summary>
    public Task<GuildMemberMgmtResultSnapshot> RejectRequestAsync(
        PlayerId actorId,
        PlayerId targetId,
        CancellationToken ct
    );

    /// <summary>Takes in everybody currently waiting.</summary>
    public Task<GuildMemberMgmtResultSnapshot> ApproveAllRequestsAsync(
        PlayerId actorId,
        CancellationToken ct
    );

    /// <summary>Promotes a member to admin, or demotes one. The owner's alone to do.</summary>
    public Task<GuildMemberMgmtResultSnapshot> SetAdminAsync(
        PlayerId actorId,
        PlayerId targetId,
        bool isAdmin,
        CancellationToken ct
    );

    /// <summary>
    /// Removes a member, optionally blocking them from rejoining. Leaving is the same call with
    /// the actor as the target, which is how the client sends it.
    /// </summary>
    public Task<GuildMemberMgmtResultSnapshot> KickAsync(
        PlayerId actorId,
        PlayerId targetId,
        bool block,
        CancellationToken ct
    );

    /// <summary>Lets a blocked player back in as far as being able to ask again.</summary>
    public Task<GuildMemberMgmtResultSnapshot> UnblockAsync(
        PlayerId actorId,
        PlayerId targetId,
        CancellationToken ct
    );

    // Invitations. The open ones are the invited player's (IPlayerGuildInvitationGrain); who may
    // invite, and whether the group takes another member, is the group's.

    /// <summary>
    /// Invites a player on behalf of the owner or an admin. <paramref name="source"/> is where
    /// from; the caller has checked that the two are in the homeroom for that one.
    /// </summary>
    public Task<GuildInvitationResultType> InviteAsync(
        PlayerId actorId,
        PlayerId targetId,
        GuildInvitationSourceType source,
        CancellationToken ct
    );

    /// <summary>Makes a player with an open invitation a member, whatever the group's type.</summary>
    public Task<GuildInvitationActionResultSnapshot> AcceptInvitationAsync(
        PlayerId playerId,
        int invitationId,
        CancellationToken ct
    );

    /// <summary>The owner or an admin takes an open invitation back.</summary>
    public Task<GuildInvitationActionResultSnapshot> CancelInvitationAsync(
        PlayerId actorId,
        int invitationId,
        CancellationToken ct
    );

    /// <summary>See <see cref="IGroupInvitationWiredGateway.InviteByWiredAsync"/>.</summary>
    public Task<bool> InviteByWiredAsync(PlayerId targetId, RoomId roomId, CancellationToken ct);

    /// <summary>See <see cref="IGroupInvitationWiredGateway.RemoveByWiredAsync"/>.</summary>
    public Task<bool> RemoveByWiredAsync(
        PlayerId targetId,
        bool cancelInvitation,
        CancellationToken ct
    );

    /// <summary>
    /// A page of the roster for the member window. How big a page is comes from the module's
    /// config, not from the caller.
    /// </summary>
    public Task<GuildMemberPageSnapshot?> GetMembersPageAsync(
        PlayerId viewerId,
        int pageIndex,
        string nameFilter,
        GuildMemberSearchType searchType,
        CancellationToken ct
    );

    /// <summary>
    /// Deletes the group and tells everyone who was in it. Owner only, and refused for a group
    /// larger than the hotel allows to be deleted at all.
    /// </summary>
    public Task<bool> DeactivateAsync(PlayerId actorId, CancellationToken ct);

    // Staff, from the admin panel: what the owner could do, done by someone who isn't in the group.
    // The owner's open window is nudged as if they had done it, and the staff member is logged.

    /// <summary>
    /// Renames the group and replaces its description, as staff typed them (clamped to the
    /// hotel's lengths, not word-filtered). False for an empty name or a group there isn't.
    /// </summary>
    public Task<bool> StaffRenameAsync(
        PlayerId staffId,
        string name,
        string description,
        CancellationToken ct
    );

    /// <summary>Puts the group's badge back to the editor's default one. False for a group there isn't.</summary>
    public Task<bool> StaffResetBadgeAsync(PlayerId staffId, CancellationToken ct);

    /// <summary>
    /// Takes a member, admin, request or block out of the group. The owner can't be removed: the
    /// group is deleted instead. False when the player isn't in it.
    /// </summary>
    public Task<bool> StaffRemoveMemberAsync(
        PlayerId staffId,
        PlayerId targetId,
        CancellationToken ct
    );

    /// <summary>
    /// Deletes the group as its owner deleting it would, whatever its size or the hotel's deletion
    /// setting. False for a group there isn't.
    /// </summary>
    public Task<bool> StaffDeleteAsync(PlayerId staffId, CancellationToken ct);

    // The group chat (the messenger's conversation with id minus the group id). Who is listening
    // is held in memory only: a member's messenger joins when its owner comes online or joins the
    // group and leaves when they go offline or leave it. The messenger awaits these, so the two
    // that only touch memory are interleaved; this grain never calls a messenger.

    /// <summary>Starts sending the group chat to a member's session. False for a non-member.</summary>
    [AlwaysInterleave]
    public Task<bool> JoinChatAsync(PlayerId playerId, CancellationToken ct);

    /// <summary>Stops sending the group chat to a player.</summary>
    [AlwaysInterleave]
    public Task LeaveChatAsync(PlayerId playerId, CancellationToken ct);

    /// <summary>
    /// Sends a member's line to every other member listening. False, and nothing sent, when the
    /// sender is not a member.
    /// </summary>
    public Task<bool> SendChatMessageAsync(
        PlayerId senderId,
        string senderName,
        string senderFigure,
        string message,
        string messageId,
        CancellationToken ct
    );
}
