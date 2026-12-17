using System.Collections.Immutable;
using Orleans;
using Turbo.Primitives.Guilds.Enums;
using Turbo.Primitives.Guilds.Snapshots;
using Turbo.Primitives.Networking;

namespace Turbo.Primitives.Messages.Outgoing.Users;

/// <summary>
/// A page of one list of the groups window, or why there is none. The client takes it only when the
/// request, list, page, size and search are the ones it last asked for.
/// </summary>
[GenerateSerializer, Immutable]
public sealed record GroupsOverviewMessageComposer : IComposer
{
    [Id(0)]
    public required int RequestId { get; init; }

    [Id(1)]
    public required GuildInvitationResultType Result { get; init; }

    [Id(2)]
    public required GuildOverviewCategoryType Category { get; init; }

    [Id(3)]
    public required int PageIndex { get; init; }

    [Id(4)]
    public required int PageSize { get; init; }

    /// <summary>The search as the client sent it: it compares the two.</summary>
    [Id(5)]
    public required string Query { get; init; }

    [Id(6)]
    public required int TotalEntries { get; init; }

    [Id(7)]
    public required ImmutableArray<GuildOverviewEntrySnapshot> Entries { get; init; }
}
