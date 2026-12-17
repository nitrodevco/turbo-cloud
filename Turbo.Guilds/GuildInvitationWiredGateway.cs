using System.Threading;
using System.Threading.Tasks;
using Orleans;
using Turbo.Primitives.Guilds;
using Turbo.Primitives.Orleans;
using Turbo.Primitives.Players;
using Turbo.Primitives.Rooms;

namespace Turbo.Guilds;

/// <inheritdoc cref="IGroupInvitationWiredGateway"/>
internal sealed class GuildInvitationWiredGateway(IGrainFactory grainFactory)
    : IGroupInvitationWiredGateway
{
    private readonly IGrainFactory _grainFactory = grainFactory;

    public Task<bool> InviteByWiredAsync(
        GuildId groupId,
        PlayerId userId,
        RoomId roomId,
        CancellationToken ct
    ) =>
        groupId.Value <= 0
            ? Task.FromResult(false)
            : _grainFactory.GetGuildGrain(groupId).InviteByWiredAsync(userId, roomId, ct);

    public Task<bool> RemoveByWiredAsync(
        GuildId groupId,
        PlayerId userId,
        bool cancelInvitation,
        CancellationToken ct
    ) =>
        groupId.Value <= 0
            ? Task.FromResult(false)
            : _grainFactory.GetGuildGrain(groupId).RemoveByWiredAsync(userId, cancelInvitation, ct);
}
