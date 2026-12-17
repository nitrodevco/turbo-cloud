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
/// An invitation from a group's invite friends window.
/// </summary>
public class InviteFriendToGroupMessageHandler(IGrainFactory grainFactory)
    : IMessageHandler<InviteFriendToGroupMessage>
{
    private readonly IGrainFactory _grainFactory = grainFactory;

    public async ValueTask HandleAsync(
        InviteFriendToGroupMessage message,
        MessageContext ctx,
        CancellationToken ct
    )
    {
        var result = await _grainFactory
            .GetGuildGrain(message.GuildId)
            .InviteAsync(
                ctx.PlayerId,
                message.PlayerId,
                GuildInvitationSourceType.FriendsWindow,
                ct
            )
            .ConfigureAwait(false);

        await ctx.SendComposerAsync(
                new GroupInviteResultMessageComposer
                {
                    GuildId = message.GuildId,
                    PlayerId = message.PlayerId,
                    Result = result,
                },
                ct
            )
            .ConfigureAwait(false);
    }
}
