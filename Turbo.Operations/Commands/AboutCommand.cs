using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Orleans;
using Turbo.Primitives.Commands;
using Turbo.Primitives.Networking.Protocol;
using Turbo.Primitives.Orleans;
using Turbo.Primitives.Players.Permissions;

namespace Turbo.Operations.Commands;

/// <summary>
/// <c>:about</c>. What is running, in one notice: the commit this server was built from, the
/// commit the executor's client says it was built from, and the revision of the packet ids the
/// two speak. The console, which has no client, is shown the other two.
/// </summary>
[Command("about", Description = "See which server and client builds are running")]
[RequiresPermission(PermissionNodes.Command.ABOUT)]
public sealed class AboutCommand(IGrainFactory grainFactory, IPacketProtocol protocol)
    : IOperatorCommand<NoArguments>
{
    private const string REPORTED = "reported";
    private const string UNKNOWN = "unknown";

    /// <summary>As many characters of a commit id as nitro-next names its build with.</summary>
    private const int COMMIT_LENGTH = 12;

    /// <summary>
    /// The commit this server was built from: what the SDK writes after the <c>+</c> of the
    /// informational version when it builds in a git checkout. <c>unknown</c> for a build made
    /// outside one.
    /// </summary>
    public static string ServerCommit { get; } = CommitOf(typeof(AboutCommand).Assembly);

    public async ValueTask<CommandResult> ExecuteAsync(
        IOperatorCommandContext ctx,
        NoArguments arguments,
        CancellationToken ct
    )
    {
        var lines = new List<string> { $"Turbo commit: {ServerCommit}" };

        if (ctx.Executor.PlayerId is { } playerId)
        {
            var build = await grainFactory.GetPlayerPresenceGrain(playerId).GetClientBuildAsync(ct);

            lines.Add($"Nitro commit: {(build.Length > 0 ? build : UNKNOWN)}");
        }

        lines.Add($"Revision: {protocol.Revision}");

        await ctx.Executor.NoticeAsync(lines, ct);

        return CommandResult.Done(REPORTED);
    }

    private static string CommitOf(Assembly assembly)
    {
        var version = assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()
            ?.InformationalVersion;
        var plus = version?.IndexOf('+') ?? -1;

        if (version is null || plus < 0 || plus == version.Length - 1)
            return UNKNOWN;

        var commit = version[(plus + 1)..];

        return commit.Length <= COMMIT_LENGTH ? commit : commit[..COMMIT_LENGTH];
    }
}
