using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Orleans;
using Turbo.Admin.Api.Contracts;
using Turbo.Admin.Players;
using Turbo.Primitives.Commands;
using Turbo.Primitives.Orleans;
using Turbo.Primitives.Players;
using Turbo.Primitives.Players.Permissions;

namespace Turbo.Admin.Api;

/// <summary>
/// Finding and looking at players, for staff with <c>admin.players.view</c>, and acting on them.
/// An action (ban, silence, warn, give, ...) is the hotel's own operator command, written by
/// <see cref="PlayerActionLine"/> and run as the staff member through <see cref="PanelCommands"/>:
/// their command node, the command's guards, its notices and the command log, as in game. The
/// sanctions log, every player's bans and cautions, is here too: it is what a player's page says
/// about them, for every player, under the same node.
/// </summary>
internal sealed class PlayerEndpoints(
    IGrainFactory grainFactory,
    AdminPlayerQueries players,
    AdminSanctions sanctions,
    ICommandRegistryProvider registryProvider,
    IOperatorCommandRunner runner
)
{
    private const string NO_ACCESS = "You can't look up players.";

    public void Map(RouteGroupBuilder secured)
    {
        var group = secured
            .MapGroup("/players")
            .RequirePermission(PermissionNodes.Admin.PLAYERS_VIEW, NO_ACCESS);

        group.MapGet("/", SearchAsync);
        group.MapGet("/abilities", AbilitiesAsync);
        group.MapGet("/{id:int}", GetAsync);
        group.MapGet("/{id:int}/inventory", InventoryAsync);
        group
            .MapPost("/{id:int}/actions", ActAsync)
            .ChecksInHandler("Each action runs as its command, which checks its own node.");

        secured
            .MapGet("/sanctions", SanctionsAsync)
            .RequirePermission(PermissionNodes.Admin.PLAYERS_VIEW, NO_ACCESS);
    }

    private async Task<IResult> SanctionsAsync(
        string? player,
        string? kind,
        bool? active,
        int? page,
        string? sort,
        string? dir,
        CancellationToken ct
    ) =>
        Results.Ok(
            await sanctions
                .SearchAsync(player, kind, active, page ?? 1, sort, dir, ct)
                .ConfigureAwait(false)
        );

    private async Task<IResult> AbilitiesAsync(HttpContext http, CancellationToken ct)
    {
        var resolved = await grainFactory
            .GetPlayerPermissionGrain(AdminIdentity.Of(http).PlayerId)
            .GetResolvedAsync(ct)
            .ConfigureAwait(false);

        return Results.Ok(
            new PlayerAbilities(
                resolved.Has(PermissionNodes.Command.BAN),
                resolved.Has(PermissionNodes.Command.UNBAN),
                resolved.Has(PermissionNodes.Command.SILENCE),
                resolved.Has(PermissionNodes.Command.TRADELOCK),
                resolved.Has(PermissionNodes.Command.SAFETYLOCK),
                resolved.Has(PermissionNodes.Command.DISCONNECT),
                resolved.Has(PermissionNodes.Command.WARN),
                resolved.Has(PermissionNodes.Command.ALERT),
                resolved.Has(PermissionNodes.Command.GIVE),
                resolved.Has(PermissionNodes.Command.GIVEBADGE),
                resolved.Has(PermissionNodes.Command.TAKEBADGE),
                resolved.Has(PermissionNodes.Command.GIVEITEM),
                resolved.Has(PermissionNodes.Command.GIFT),
                resolved.Has(PermissionNodes.Admin.PLAYERS_CREATE),
                resolved.Has(PermissionNodes.Admin.TICKETS_ISSUE),
                resolved.Has(PermissionNodes.Admin.ACCOUNTS_MANAGE),
                resolved.Has(PermissionNodes.Admin.PLAYERS_SYSTEM)
            )
        );
    }

    private async Task<IResult> ActAsync(
        HttpContext http,
        int id,
        PlayerActionRequest request,
        CancellationToken ct
    )
    {
        var names = await grainFactory
            .GetPlayerDirectoryGrain()
            .GetPlayerNamesAsync([PlayerId.Parse(id)], ct)
            .ConfigureAwait(false);

        if (!names.TryGetValue(PlayerId.Parse(id), out var name))
            return AdminResults.Error(StatusCodes.Status404NotFound, $"There is no player {id}.");

        var (line, error) = PlayerActionLine.Build(name, request);

        if (line is null)
            return AdminResults.Error(
                StatusCodes.Status400BadRequest,
                error ?? "That can't be done."
            );

        return Results.Ok(
            await new PanelCommands(grainFactory, registryProvider, runner)
                .RunAsync(AdminIdentity.Of(http), line)
                .ConfigureAwait(false)
        );
    }

    private async Task<IResult> SearchAsync(
        string? q,
        string? by,
        bool? online,
        int? page,
        string? sort,
        string? dir,
        CancellationToken ct
    ) =>
        Results.Ok(
            await players
                .SearchAsync(q, ModeOf(by), online ?? false, page ?? 1, sort, dir, ct)
                .ConfigureAwait(false)
        );

    private async Task<IResult> GetAsync(int id, CancellationToken ct) =>
        await players.GetAsync(id, ct).ConfigureAwait(false) is { } player
            ? Results.Ok(player)
            : AdminResults.Error(StatusCodes.Status404NotFound, $"There is no player {id}.");

    private async Task<IResult> InventoryAsync(int id, CancellationToken ct) =>
        await players.GetInventoryAsync(id, ct).ConfigureAwait(false) is { } inventory
            ? Results.Ok(inventory)
            : AdminResults.Error(StatusCodes.Status404NotFound, $"There is no player {id}.");

    private static PlayerSearchMode ModeOf(string? by) =>
        Enum.TryParse<PlayerSearchMode>(by, ignoreCase: true, out var mode)
            ? mode
            : PlayerSearchMode.Name;
}
