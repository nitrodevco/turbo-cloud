using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Turbo.Primitives.Guilds;
using Turbo.Primitives.Guilds.Enums;
using Turbo.Primitives.Guilds.Snapshots;
using Turbo.Primitives.Orleans;
using Turbo.Primitives.Players;
using Turbo.Primitives.Rooms;

namespace Turbo.Guilds.Grains;

/// <summary>
/// Inviting to the group: who may, and whether there is room for who they invite. The open
/// invitations belong to the invited players' own grains, which this one awaits and which never
/// ask a group back.
///
/// An invitation stands as it was made: neither the group turning private nor the inviter losing
/// their rank withdraws it, and the owner can see and cancel it in the members window.
/// </summary>
internal sealed partial class GuildGrain
{
    public async Task<GuildInvitationResultType> InviteAsync(
        PlayerId actorId,
        PlayerId targetId,
        GuildInvitationSourceType source,
        CancellationToken ct
    )
    {
        if (_state.Guild is not { } guild)
            return GuildInvitationResultType.GroupUnavailable;

        if (targetId <= 0 || targetId == actorId)
            return GuildInvitationResultType.InvalidRequest;

        if (!CanManage(actorId))
            return GuildInvitationResultType.NotAllowed;

        if (guild.Type == GuildType.Private && guild.OwnerId != actorId)
            return GuildInvitationResultType.OwnerOnly;

        if (await WhyNotToTakeAsync(targetId, ct) is { } refusal)
            return refusal;

        if (!await _grainFactory.GetPlayerGuildInvitationGrain(actorId).TryCountSentAsync(ct))
            return GuildInvitationResultType.TooManyInvitations;

        return await _grainFactory
            .GetPlayerGuildInvitationGrain(targetId)
            .AddAsync(
                new GuildInvitationRequestSnapshot
                {
                    Guild = BuildOverview(guild, GetRank(targetId)),
                    InviterId = actorId,
                    RoomId =
                        source == GuildInvitationSourceType.Homeroom
                            ? guild.RoomId
                            : RoomId.Parse(0),
                    Source = source,
                },
                ct
            );
    }

    public async Task<bool> InviteByWiredAsync(
        PlayerId targetId,
        RoomId roomId,
        CancellationToken ct
    )
    {
        if (_state.Guild is not { } guild || targetId <= 0)
            return false;

        if (await WhyNotToTakeAsync(targetId, ct) is not null)
            return false;

        var result = await _grainFactory
            .GetPlayerGuildInvitationGrain(targetId)
            .AddAsync(
                new GuildInvitationRequestSnapshot
                {
                    Guild = BuildOverview(guild, GetRank(targetId)),
                    InviterId = PlayerId.Parse(0),
                    RoomId = roomId,
                    Source = GuildInvitationSourceType.Wired,
                },
                ct
            );

        return result == GuildInvitationResultType.Success;
    }

    public async Task<GuildInvitationActionResultSnapshot> AcceptInvitationAsync(
        PlayerId playerId,
        int invitationId,
        CancellationToken ct
    )
    {
        if (_state.Guild is not { } guild)
            return GuildInvitationActionResultSnapshot.Gone(
                GuildInvitationResultType.GroupUnavailable
            );

        var invitations = _grainFactory.GetPlayerGuildInvitationGrain(playerId);
        var invitation = await invitations.GetAsync(invitationId, ct);

        if (invitation is null || invitation.GuildId != guild.GuildId)
            return GuildInvitationActionResultSnapshot.Gone(GuildInvitationResultType.Unavailable);

        if (await WhyNotToTakeAsync(playerId, ct) is { } refusal)
        {
            // Full, or the player's own limit: "You can try accepting the invitation later".
            if (
                refusal
                is not (
                    GuildInvitationResultType.AlreadyMember
                    or GuildInvitationResultType.Unavailable
                )
            )
                return GuildInvitationActionResultSnapshot.Kept(refusal);

            // Becoming a member or being blocked drops the invitation, so neither should be left.
            await invitations.RemoveAsync(invitationId, ct);

            return GuildInvitationActionResultSnapshot.Gone(refusal);
        }

        // The badge is worn by the handler once the details are out, as for a join.
        await AddOrUpdateMemberAsync(playerId, GuildMemberRank.Member, ct, wearIfNone: false);
        await PublishMembershipUpdatedAsync(playerId, ct, tellMember: false);

        return new GuildInvitationActionResultSnapshot
        {
            Result = GuildInvitationResultType.Success,
            StillPending = false,
            Guild = BuildOverview(guild, GetRank(playerId)),
        };
    }

    public async Task<GuildInvitationActionResultSnapshot> CancelInvitationAsync(
        PlayerId actorId,
        int invitationId,
        CancellationToken ct
    )
    {
        if (_state.Guild is null)
            return GuildInvitationActionResultSnapshot.Gone(
                GuildInvitationResultType.GroupUnavailable
            );

        if (!CanManage(actorId))
            return GuildInvitationActionResultSnapshot.Kept(GuildInvitationResultType.NotAllowed);

        int? invitedId;

        await using (var dbCtx = await _dbCtxFactory.CreateDbContextAsync(ct))
        {
            invitedId = await dbCtx
                .GuildInvitations.Where(x =>
                    x.Id == invitationId && x.GuildEntityId == GuildId.Value
                )
                .Select(x => (int?)x.PlayerEntityId)
                .FirstOrDefaultAsync(ct);
        }

        var cancelled =
            invitedId is { } playerId
            && await _grainFactory
                .GetPlayerGuildInvitationGrain(PlayerId.Parse(playerId))
                .RemoveAsync(invitationId, ct);

        return GuildInvitationActionResultSnapshot.Gone(
            cancelled ? GuildInvitationResultType.Success : GuildInvitationResultType.Unavailable
        );
    }

    public async Task<bool> RemoveByWiredAsync(
        PlayerId targetId,
        bool cancelInvitation,
        CancellationToken ct
    )
    {
        if (_state.Guild is not { } guild || targetId <= 0 || targetId == guild.OwnerId)
            return false;

        var removed = GuildMemberRanks.IsMember(GetRank(targetId));

        if (removed)
        {
            await RemoveMemberAsync(targetId, ct);
            await PublishMemberRemovedAsync(targetId, leaving: false, ct);
        }

        var cancelled =
            cancelInvitation
            && await _grainFactory
                .GetPlayerGuildInvitationGrain(targetId)
                .RemoveForGuildAsync(guild.GuildId, ct);

        return removed || cancelled;
    }

    /// <summary>
    /// Why this player cannot become a member now, or null when they can. Asked when they are
    /// invited and again when they accept.
    /// </summary>
    private async Task<GuildInvitationResultType?> WhyNotToTakeAsync(
        PlayerId playerId,
        CancellationToken ct
    )
    {
        var rank = GetRank(playerId);

        if (GuildMemberRanks.IsMember(rank))
            return GuildInvitationResultType.AlreadyMember;

        if (rank == GuildMemberRank.Blocked)
            return GuildInvitationResultType.Unavailable;

        if (FreeMemberSlots() == 0)
            return GuildInvitationResultType.GroupFull;

        if (await CanTakeAnotherGroupAsync(playerId, ct))
            return null;

        return await _grainFactory.HasActiveClubAsync(playerId, ct)
            ? GuildInvitationResultType.MembershipLimitReached
            : GuildInvitationResultType.MembershipAllowanceReached;
    }

    /// <summary>Becoming a member, however, or being blocked leaves no invitation to answer.</summary>
    private Task DropInvitationAsync(PlayerId playerId, CancellationToken ct) =>
        _grainFactory.GetPlayerGuildInvitationGrain(playerId).RemoveForGuildAsync(GuildId, ct);

    private GuildOverviewSnapshot BuildOverview(GuildSnapshot guild, GuildMemberRank? rank) =>
        new()
        {
            GuildId = guild.GuildId,
            Name = guild.Name,
            Description = guild.Description,
            BadgeCode = guild.BadgeCode,
            MemberCount = CountOfMembers(),
            Role = GuildOverviewRoles.FromRank(rank),
            RoomId = guild.RoomId,
        };
}
