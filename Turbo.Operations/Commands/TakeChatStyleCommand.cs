using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Orleans;
using Turbo.Primitives.Commands;
using Turbo.Primitives.Orleans;
using Turbo.Primitives.Players.Permissions;

namespace Turbo.Operations.Commands;

public sealed record TakeChatStyleArguments(
    [Selectors(PermissionNodes.Command.GIVE_MASS)] PlayerTarget Who,
    int Style
);

/// <summary>
/// <c>:takechatstyle name id</c>. Takes an owned chat style back; a player speaking with it goes
/// back to the plain bubble. <c>@room</c> and <c>@online</c> need <c>command.give.mass</c> and
/// are always logged.
/// </summary>
[Command(
    "takechatstyle",
    Description = "Take a chat style from a player",
    Category = CommandCategories.SUPPORT
)]
[RequiresPermission(PermissionNodes.Command.TAKECHATSTYLE)]
public sealed class TakeChatStyleCommand(IGrainFactory grainFactory)
    : IOperatorCommand<TakeChatStyleArguments>
{
    private const string TAKEN = "taken";
    private const string TAKEN_MANY = "taken_many";
    private const string NOT_TAKEN = "not_taken";

    public IReadOnlyDictionary<string, string> DefaultTexts { get; } =
        new Dictionary<string, string>
        {
            [TAKEN] = "%0% no longer has chat style %1%.",
            [TAKEN_MANY] = "Chat style %1% was taken from %0% players.",
            [NOT_TAKEN] = "%0% does not own chat style %1%.",
        };

    public async ValueTask<CommandResult> ExecuteAsync(
        IOperatorCommandContext ctx,
        TakeChatStyleArguments arguments,
        CancellationToken ct
    )
    {
        var selection = await ctx.SelectAsync(arguments.Who, ct);

        if (selection.Failure is { } failure)
            return failure;

        var style = arguments.Style.ToString(CultureInfo.InvariantCulture);
        var batch = await ctx.ExecuteBatchAsync(
            selection.Players,
            1,
            async (player, token) =>
                await grainFactory
                    .GetPlayerSettingsGrain(player.Id)
                    .RevokeChatStyleAsync(arguments.Style, token),
            ct
        );

        await Task.WhenAll(
            batch
                .Targets.Where(x => x.Succeeded > 0)
                .Select(x =>
                    ctx.NotifyAsync(
                        x.PlayerId,
                        "command.takechatstyle.notice",
                        "A moderator removed chat style %0% from your account.",
                        [style],
                        ct
                    )
                )
        );

        var completed = selection.IsSelector
            ? CommandResult.Done(
                TAKEN_MANY,
                batch.CompletedTargets.ToString(CultureInfo.InvariantCulture),
                style
            )
            : CommandResult.Done(TAKEN, selection.Players[0].Name, style);

        return batch.ToResult(
            completed,
            selection.IsSelector
                ? default
                : CommandResult.Fail(NOT_TAKEN, selection.Players[0].Name, style)
        );
    }
}
