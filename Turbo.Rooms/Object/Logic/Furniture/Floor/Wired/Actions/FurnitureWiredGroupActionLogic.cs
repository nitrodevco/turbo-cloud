using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Action;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Guilds;
using Turbo.Primitives.Guilds.Snapshots;
using Turbo.Primitives.Messages.Incoming.Userdefinedroomevents;
using Turbo.Primitives.Orleans;
using Turbo.Primitives.Players;
using Turbo.Primitives.Rooms.Enums.Wired;
using Turbo.Primitives.Rooms.Object.Furniture.Floor;
using Turbo.Primitives.Rooms.Snapshots.Wired.Variables;
using Turbo.Primitives.Rooms.Wired;
using Turbo.Rooms.Wired;

namespace Turbo.Rooms.Object.Logic.Furniture.Floor.Wired.Actions;

/// <summary>
/// Shared by "Invite to Group" and "Remove from Group" (habbo-js 140
/// <c>UnknownDefaultActionType_614c90</c>): the first param is the group, one whoever saves the
/// box owns. The editor lists the groups of whoever opened it (wired context section 9).
/// </summary>
public abstract class FurnitureWiredGroupActionLogic(
    IStuffDataFactory stuffDataFactory,
    IRoomFloorItemContext ctx
) : FurnitureWiredActionLogic(stuffDataFactory, ctx)
{
    private const int PARAM_GROUP = 0;

    public override List<WiredPlayerSourceType[]> GetAllowedPlayerSources() => [WiredSources.Users];

    protected GuildId GroupId => GuildId.Parse(GetIntParamOrDefault(PARAM_GROUP, 0));

    public override async Task<bool> ApplyWiredUpdateAsync(
        ActionContext ctx,
        UpdateWiredMessage update,
        CancellationToken ct
    )
    {
        var groupId = update.IntParams.ElementAtOrDefault(PARAM_GROUP);

        if (
            groupId <= 0
            || (await GetOwnedGroupsAsync(ctx.PlayerId, ct)).All(x => x.GroupId.Value != groupId)
        )
            throw new WiredSaveRefusedException(WiredSaveErrors.GROUP_NOT_OWNED);

        return await base.ApplyWiredUpdateAsync(ctx, update, ct);
    }

    public override async Task<List<WiredVariableContextSnapshot>> GetViewerContextSnapshotsAsync(
        PlayerId viewer,
        CancellationToken ct
    ) =>
        [
            new WiredGroupsContextSnapshot
            {
                ContextType = WiredContextType.Groups,
                Groups =
                [
                    .. (await GetOwnedGroupsAsync(viewer, ct)).Select(x =>
                        (x.GroupId.Value, x.GroupName)
                    ),
                ],
            },
        ];

    private async Task<IEnumerable<GuildInfoSnapshot>> GetOwnedGroupsAsync(
        PlayerId playerId,
        CancellationToken ct
    )
    {
        if (playerId.Value <= 0)
            return [];

        ImmutableArray<GuildInfoSnapshot> groups = await GrainFactory
            .GetPlayerGuildGrain(playerId)
            .GetMembershipsAsync(ct);

        return groups.Where(x => x.OwnerId == playerId.Value);
    }
}
