using System.Threading;
using System.Threading.Tasks;
using Orleans;
using Turbo.Messages.Registry;
using Turbo.Primitives.Guilds.Enums;
using Turbo.Primitives.Messages.Incoming.Users;
using Turbo.Primitives.Messages.Outgoing.Users;
using Turbo.Primitives.Orleans;

namespace Turbo.PacketHandlers.Users;

public class JoinHabboGroupMessageHandler(IGrainFactory grainFactory)
    : IMessageHandler<JoinHabboGroupMessage>
{
    private readonly IGrainFactory _grainFactory = grainFactory;

    public async ValueTask HandleAsync(
        JoinHabboGroupMessage message,
        MessageContext ctx,
        CancellationToken ct
    )
    {
        if (message.GuildId <= 0)
            return;

        var result = await _grainFactory
            .GetGuildGrain(message.GuildId)
            .JoinAsync(ctx.PlayerId, ct)
            .ConfigureAwait(false);

        if (result.Failure is { } reason)
        {
            await ctx.SendComposerAsync(
                    new HabboGroupJoinFailedMessageComposer { Reason = reason },
                    ct
                )
                .ConfigureAwait(false);

            return;
        }

        // A request to an exclusive group is not recorded; the refresh redraws the window the
        // player is looking at, which reads the group's details.
        if (result.Status != GuildMembershipStatus.Member)
        {
            await ctx.SendComposerAsync(
                    new GroupDetailsChangedMessageComposer { GuildId = message.GuildId },
                    ct
                )
                .ConfigureAwait(false);

            return;
        }

        await ctx.SendJoinedGroupAsync(_grainFactory, message.GuildId, ct).ConfigureAwait(false);
    }
}
