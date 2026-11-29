using System.Threading;
using System.Threading.Tasks;
using Orleans;
using Turbo.Messages.Registry;
using Turbo.Primitives.Guilds;
using Turbo.Primitives.Guilds.Enums;
using Turbo.Primitives.Messages.Incoming.Navigator;
using Turbo.Primitives.Messages.Outgoing.Navigator;
using Turbo.Primitives.Navigator;
using Turbo.Primitives.Orleans;
using Turbo.Primitives.Rooms;
using Turbo.Primitives.Rooms.Enums;

namespace Turbo.PacketHandlers.Navigator;

/// <summary>
/// Answers a room info request. With <c>enterRoom = false, roomForward = true</c> the client
/// picked the room in the navigator. <c>OpeningConnection</c> tells the client whether the server
/// is opening the room on its behalf; when false the client shows the doorbell or password prompt,
/// or sends OpenFlatConnection itself. With <c>enterRoom = true</c> the client is already inside
/// and only wants the info. A room id with no room behind it (deleted, or never there) gets no
/// answer at all, as on Habbo (official client capture 2026-10-18, 7 of 7 requests silent): every
/// client entry path asks for the room first and enters only on its result, so the player stays
/// where they are.
/// </summary>
public class GetGuestRoomMessageHandler(
    IRoomService roomService,
    IGrainFactory grainFactory,
    INavigatorService navigatorService
) : IMessageHandler<GetGuestRoomMessage>
{
    private readonly IRoomService _roomService = roomService;
    private readonly IGrainFactory _grainFactory = grainFactory;
    private readonly INavigatorService _navigatorService = navigatorService;

    public ValueTask HandleAsync(
        GetGuestRoomMessage message,
        MessageContext ctx,
        CancellationToken ct
    ) =>
        new(
            !message.EnterRoom && message.RoomForward
                ? RoomTelemetry.MeasureAsync(RoomTelemetry.NAVIGATOR_ENTRY, message.RoomId, () =>
                    HandleRequestAsync(message, ctx, ct)
                )
                : HandleRequestAsync(message, ctx, ct)
        );

    private async Task HandleRequestAsync(
        GetGuestRoomMessage message,
        MessageContext ctx,
        CancellationToken ct
    )
    {
        if (message.RoomId <= 0)
            return;

        // Asked before the room grain, whose activation would fail on the missing row.
        if (!await _navigatorService.RoomExistsAsync(message.RoomId, ct).ConfigureAwait(false))
            return;

        var roomGrain = _grainFactory.GetRoomGrain(message.RoomId);
        var snapshot = await roomGrain.GetSnapshotAsync(ct).ConfigureAwait(false);
        var population = await roomGrain.GetRoomPopulationAsync(ct).ConfigureAwait(false);
        var allInRoomMuted = await roomGrain.GetIsRoomMutedAsync(ct).ConfigureAwait(false);

        var isNavigatorForward = !message.EnterRoom && message.RoomForward;
        var access = RoomEntryAccessType.Allowed;
        var bypassDoor = false;

        if (isNavigatorForward)
        {
            bypassDoor = await _grainFactory
                .PassesRoomDoorAsync(ctx.PlayerId, message.RoomId, ct)
                .ConfigureAwait(false);
            access = await _roomService
                .CheckRoomEntryAccessAsync(
                    ctx.PlayerId,
                    message.RoomId,
                    password: null,
                    bypassDoor,
                    ct
                )
                .ConfigureAwait(false);
        }

        // A full room the player may wait in is opened for them as well: the client would ask
        // its own door otherwise, and offer a rights holder the doorbell of a locked one.
        var isOpening =
            isNavigatorForward
            && access is RoomEntryAccessType.Allowed or RoomEntryAccessType.Queue;
        if (isNavigatorForward)
            RoomTelemetry.RecordEntryAccess(access);

        // Two different grains, asked side by side. A handler may await both: neither the room
        // nor the group grain is waiting on the session that sent this.
        var controllerLevelTask = roomGrain.GetControllerLevelAsync(ctx.PlayerId, ct);
        var guildRankTask = snapshot.Guild is { } guild
            ? _grainFactory.GetGuildGrain(guild.GuildId).GetMemberRankAsync(ctx.PlayerId, ct)
            : Task.FromResult<GuildMemberRank?>(null);

        await Task.WhenAll(controllerLevelTask, guildRankTask).ConfigureAwait(false);

        var groupMember = GuildMemberRanks.IsMember(await guildRankTask.ConfigureAwait(false));
        var canMute = (await controllerLevelTask.ConfigureAwait(false)).IsAllowedBy(
            snapshot.ModSettings.WhoCanMute
        );

        await ctx.SendComposerAsync(
                new GetGuestRoomResultMessageComposer
                {
                    EnterRoom = message.EnterRoom,
                    RoomInfo = snapshot with { Population = population },
                    RoomForward = message.RoomForward,
                    StaffPick = snapshot.StaffPick,
                    IsGroupMember = groupMember,
                    AllInRoomMuted = allInRoomMuted,
                    CanMute = canMute,
                    OpeningConnection = isOpening,
                },
                ct
            )
            .ConfigureAwait(false);

        if (isOpening)
            await _roomService
                .OpenRoomForPlayerIdAsync(
                    ctx.AsActionContext(),
                    ctx.PlayerId,
                    message.RoomId,
                    access,
                    password: null,
                    bypassDoor,
                    ct
                )
                .ConfigureAwait(false);
    }
}
