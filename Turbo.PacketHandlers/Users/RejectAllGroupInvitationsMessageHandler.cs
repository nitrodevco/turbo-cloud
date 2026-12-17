using System.Threading;
using System.Threading.Tasks;
using Orleans;
using Turbo.Messages.Registry;
using Turbo.Primitives.Guilds;
using Turbo.Primitives.Guilds.Enums;
using Turbo.Primitives.Messages.Incoming.Users;
using Turbo.Primitives.Messages.Outgoing.Users;
using Turbo.Primitives.Orleans;

namespace Turbo.PacketHandlers.Users;

/// <summary>
/// Rejects every open invitation, once the player confirmed it.
/// </summary>
public class RejectAllGroupInvitationsMessageHandler(IGrainFactory grainFactory)
    : IMessageHandler<RejectAllGroupInvitationsMessage>
{
    private readonly IGrainFactory _grainFactory = grainFactory;

    public async ValueTask HandleAsync(
        RejectAllGroupInvitationsMessage message,
        MessageContext ctx,
        CancellationToken ct
    )
    {
        await _grainFactory
            .GetPlayerGuildInvitationGrain(ctx.PlayerId)
            .RemoveAllAsync(ct)
            .ConfigureAwait(false);

        await ctx.SendComposerAsync(
                new GroupInvitationActionResultMessageComposer
                {
                    InvitationId = 0,
                    GuildId = GuildId.Parse(0),
                    Action = GuildInvitationActionType.RejectAll,
                    Result = GuildInvitationResultType.Success,
                    StillPending = false,
                    PendingCount = 0,
                },
                ct
            )
            .ConfigureAwait(false);
    }
}
