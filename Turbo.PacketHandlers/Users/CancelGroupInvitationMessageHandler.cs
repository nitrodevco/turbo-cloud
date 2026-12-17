using System.Threading;
using System.Threading.Tasks;
using Orleans;
using Turbo.Messages.Registry;
using Turbo.Primitives.Guilds.Enums;
using Turbo.Primitives.Messages.Incoming.Users;
using Turbo.Primitives.Messages.Outgoing.Users;
using Turbo.Primitives.Orleans;

namespace Turbo.PacketHandlers.Users;

/// <summary>
/// The owner or an admin takes an invitation back in the members window's invited list. The group
/// tells the invited player.
/// </summary>
public class CancelGroupInvitationMessageHandler(IGrainFactory grainFactory)
    : IMessageHandler<CancelGroupInvitationMessage>
{
    private readonly IGrainFactory _grainFactory = grainFactory;

    public async ValueTask HandleAsync(
        CancelGroupInvitationMessage message,
        MessageContext ctx,
        CancellationToken ct
    )
    {
        var result = await _grainFactory
            .GetGuildGrain(message.GuildId)
            .CancelInvitationAsync(ctx.PlayerId, message.InvitationId, ct)
            .ConfigureAwait(false);

        await ctx.SendComposerAsync(
                new GroupInvitationActionResultMessageComposer
                {
                    InvitationId = message.InvitationId,
                    GuildId = message.GuildId,
                    Action = GuildInvitationActionType.Cancel,
                    Result = result.Result,
                    StillPending = result.StillPending,
                },
                ct
            )
            .ConfigureAwait(false);
    }
}
