using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Options;
using Orleans;
using Turbo.Operations.Configuration;
using Turbo.Primitives.Commands;
using Turbo.Primitives.Messages.Outgoing.Quest;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Players.Permissions;

namespace Turbo.Operations.Commands;

public sealed record PopupArguments(
    [Selectors(PermissionNodes.Command.ALERT_MASS)] PlayerTarget Who,
    RestOfLine Picture
);

/// <summary>
/// <c>:popup name address</c>. The client's picture pop-up for one player: a picture by its
/// address in a window with nothing else. <c>@room</c> and <c>@online</c> need
/// <c>command.alert.mass</c>, as <c>:alert</c> does.
/// </summary>
[Command(
    "popup",
    Description = "Show a player a picture in a pop-up",
    Category = CommandCategories.ANNOUNCEMENTS
)]
[RequiresPermission(PermissionNodes.Command.POPUP)]
public sealed class PopupCommand(
    IGrainFactory grainFactory,
    ISessionGateway sessionGateway,
    IOptions<OperationsConfig> config
) : IOperatorCommand<PopupArguments>
{
    public IReadOnlyDictionary<string, string> DefaultTexts => OperatorMessaging.DefaultTexts;

    public ValueTask<CommandResult> ExecuteAsync(
        IOperatorCommandContext ctx,
        PopupArguments arguments,
        CancellationToken ct
    ) =>
        OperatorMessaging.SendAsync(
            ctx,
            grainFactory,
            sessionGateway,
            arguments.Who,
            arguments.Picture.Text,
            config.Value.MaxAlertLength,
            new EpicPopupMessageComposer { ImageUri = arguments.Picture.Text },
            ct
        );
}
