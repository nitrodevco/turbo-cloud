using Turbo.Primitives.Guilds.Enums;
using Turbo.Primitives.Networking;

namespace Turbo.Primitives.Messages.Incoming.Users;

/// <summary>Asks for a page of one list of the groups window.</summary>
public record GetGroupsOverviewMessage : IMessageEvent
{
    /// <summary>The client's own number for the request, which the answer repeats.</summary>
    public int RequestId { get; init; }
    public GuildOverviewCategoryType Category { get; init; }
    public int PageIndex { get; init; }
    public int PageSize { get; init; }

    /// <summary>What the groups' names must contain, as typed.</summary>
    public string Query { get; init; } = string.Empty;
}
