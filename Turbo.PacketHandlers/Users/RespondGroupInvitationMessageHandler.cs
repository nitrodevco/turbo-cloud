using System.Threading;
using System.Threading.Tasks;
using Orleans;
using Turbo.Messages.Registry;
using Turbo.Primitives.Guilds;
using Turbo.Primitives.Guilds.Enums;
using Turbo.Primitives.Guilds.Snapshots;
using Turbo.Primitives.Messages.Incoming.Users;
using Turbo.Primitives.Messages.Outgoing.Users;
using Turbo.Primitives.Orleans;

namespace Turbo.PacketHandlers.Users;

/// <summary>
/// The answer to an invitation, from its popup or the groups window. Accepting makes the player a
/// member whatever the group's type, and is followed by what a join is.
/// </summary>
public class RespondGroupInvitationMessageHandler(IGrainFactory grainFactory)
    : IMessageHandler<RespondGroupInvitationMessage>
{
    private readonly IGrainFactory _grainFactory = grainFactory;

    public async ValueTask HandleAsync(
        RespondGroupInvitationMessage message,
        MessageContext ctx,
        CancellationToken ct
    )
    {
        var invitations = _grainFactory.GetPlayerGuildInvitationGrain(ctx.PlayerId);
        var invitation = await invitations.GetAsync(message.InvitationId, ct).ConfigureAwait(false);
        var guildId = invitation?.GuildId ?? GuildId.Parse(0);

        GuildInvitationActionResultSnapshot result;

        if (
            message.Response
            is not (GuildInvitationActionType.Accept or GuildInvitationActionType.Reject)
        )
            result = new GuildInvitationActionResultSnapshot
            {
                Result = GuildInvitationResultType.InvalidRequest,
                StillPending = invitation is not null,
            };
        else if (invitation is null)
            result = GuildInvitationActionResultSnapshot.Gone(
                GuildInvitationResultType.Unavailable
            );
        else if (message.Response == GuildInvitationActionType.Accept)
            result = await _grainFactory
                .GetGuildGrain(guildId)
                .AcceptInvitationAsync(ctx.PlayerId, message.InvitationId, ct)
                .ConfigureAwait(false);
        else
            result = GuildInvitationActionResultSnapshot.Gone(
                await invitations.RemoveAsync(message.InvitationId, ct).ConfigureAwait(false)
                    ? GuildInvitationResultType.Success
                    : GuildInvitationResultType.Unavailable
            );

        await ctx.SendComposerAsync(
                new GroupInvitationActionResultMessageComposer
                {
                    InvitationId = message.InvitationId,
                    GuildId = guildId,
                    Action = message.Response,
                    Result = result.Result,
                    StillPending = result.StillPending,
                    PendingCount = await invitations.GetCountAsync(ct).ConfigureAwait(false),
                    Guild = result.Guild,
                },
                ct
            )
            .ConfigureAwait(false);

        if (result.Guild is not null)
            await ctx.SendJoinedGroupAsync(_grainFactory, guildId, ct).ConfigureAwait(false);
    }
}
