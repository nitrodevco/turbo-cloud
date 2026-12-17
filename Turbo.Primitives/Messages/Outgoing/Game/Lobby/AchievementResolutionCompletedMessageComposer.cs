using Orleans;
using Turbo.Primitives.Networking;

namespace Turbo.Primitives.Messages.Outgoing.Game.Lobby;

/// <summary>A resolution was reached in time.</summary>
[GenerateSerializer, Immutable]
public sealed record AchievementResolutionCompletedMessageComposer : IComposer
{
    /// <summary>The class name of the furni it was made on.</summary>
    [Id(0)]
    public required string FurniName { get; init; }

    [Id(1)]
    public required string BadgeCode { get; init; }
}
