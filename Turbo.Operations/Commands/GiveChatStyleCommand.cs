using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using Orleans;
using Turbo.Primitives.Commands;
using Turbo.Primitives.Orleans;
using Turbo.Primitives.Players.Permissions;

namespace Turbo.Operations.Commands;

public sealed record GiveChatStyleArguments(
    [Selectors(PermissionNodes.Command.GIVE_MASS)] PlayerTarget Who,
    int Style
);

/// <summary>
/// <c>:givechatstyle name id</c>. Gives a chat style that has to be owned to be used: a
/// purchasable one (the client's ids 10000 to 99999) or one in its NFT range. The player's
/// client is told at once. <c>@room</c> and <c>@online</c> need <c>command.give.mass</c> and are
/// always logged.
/// </summary>
[Command(
    "givechatstyle",
    Description = "Give a player a chat style",
    Category = CommandCategories.SUPPORT
)]
[RequiresPermission(PermissionNodes.Command.GIVECHATSTYLE)]
public sealed class GiveChatStyleCommand(IGrainFactory grainFactory)
    : IOperatorCommand<GiveChatStyleArguments>
{
    private const string GIVEN = "given";
    private const string GIVEN_MANY = "given_many";
    private const string NOT_GIVEN = "not_given";

    public IReadOnlyDictionary<string, string> DefaultTexts { get; } =
        new Dictionary<string, string>
        {
            [GIVEN] = "%0% now has chat style %1%.",
            [GIVEN_MANY] = "%0% players got chat style %1%.",
            [NOT_GIVEN] =
                "%0% was not given chat style %1%: they already have it, or it is not a style a player owns.",
        };

    public async ValueTask<CommandResult> ExecuteAsync(
        IOperatorCommandContext ctx,
        GiveChatStyleArguments arguments,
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
                    .GrantChatStyleAsync(arguments.Style, token),
            ct
        );

        var completed = selection.IsSelector
            ? CommandResult.Done(
                GIVEN_MANY,
                batch.CompletedTargets.ToString(CultureInfo.InvariantCulture),
                style
            )
            : CommandResult.Done(GIVEN, selection.Players[0].Name, style);

        return batch.ToResult(
            completed,
            selection.IsSelector
                ? default
                : CommandResult.Fail(NOT_GIVEN, selection.Players[0].Name, style)
        );
    }
}
