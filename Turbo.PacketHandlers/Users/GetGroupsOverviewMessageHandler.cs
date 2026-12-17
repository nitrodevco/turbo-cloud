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
/// A page of one list of the groups window. Always answered, with the request echoed: the client
/// shows that it is loading until the answer to its last request comes.
/// </summary>
public class GetGroupsOverviewMessageHandler(IGuildOverviewService guildOverviewService)
    : IMessageHandler<GetGroupsOverviewMessage>
{
    private readonly IGuildOverviewService _guildOverviewService = guildOverviewService;

    public async ValueTask HandleAsync(
        GetGroupsOverviewMessage message,
        MessageContext ctx,
        CancellationToken ct
    )
    {
        var page = await _guildOverviewService
            .GetPageAsync(
                ctx.PlayerId,
                message.Category,
                message.PageIndex,
                message.PageSize,
                message.Query,
                ct
            )
            .ConfigureAwait(false);

        await ctx.SendComposerAsync(
                new GroupsOverviewMessageComposer
                {
                    RequestId = message.RequestId,
                    Result = page is null
                        ? GuildInvitationResultType.InvalidRequest
                        : GuildInvitationResultType.Success,
                    Category = message.Category,
                    PageIndex = message.PageIndex,
                    PageSize = message.PageSize,
                    Query = message.Query,
                    TotalEntries = page?.TotalEntries ?? 0,
                    Entries = page?.Entries ?? [],
                },
                ct
            )
            .ConfigureAwait(false);
    }
}
