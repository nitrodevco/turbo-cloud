using Orleans;
using Turbo.Primitives.Guilds;

namespace Turbo.Primitives.Rooms.Events.Player;

/// <summary>A player joined or left a group while they were in the room.</summary>
[GenerateSerializer]
public sealed record PlayerGuildMembershipChangedEvent : PlayerEvent
{
    [Id(0)]
    public required GuildId GuildId { get; init; }

    [Id(1)]
    public required bool Joined { get; init; }
}
