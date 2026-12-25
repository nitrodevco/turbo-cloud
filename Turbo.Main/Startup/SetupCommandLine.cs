using System;
using System.Collections.Generic;
using Turbo.Admin.Players;

namespace Turbo.Main.Startup;

/// <summary>The command line of <c>Turbo.Main setup</c>.</summary>
internal static class SetupCommandLine
{
    public const string COMMAND = "setup";

    public const string USAGE =
        "Usage: Turbo.Main setup [--data <groups>] [--owner <name> [--discord <id>] | --no-owner]\n"
        + "  Gets a new hotel ready, with the server stopped: makes its tables, fills in what a hotel\n"
        + "  starts with, and makes you its owner. It asks for whatever the options leave out.\n"
        + "  It can be run again: it fills only empty tables, and removes nothing.\n"
        + "  --data <groups>  what to fill in, with commas between: all, none, the ones to have\n"
        + "                   (permissions,pets) or the ones to leave out (-quests,-campaigns)\n"
        + "  --owner <name>   the hotel's owner; a player is made when there is none of that name\n"
        + "  --discord <id>   the owner's Discord user ID, to sign in to the hotel with Discord\n"
        + "  --no-owner       make no one the owner";

    public static bool IsSetupCommand(string[] args) =>
        args.Length > 0 && string.Equals(args[0], COMMAND, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Reads the options after the command. Anything it does not recognise is left in
    /// <see cref="SetupCommandOptions.HostArgs"/>, so a setting such as
    /// <c>--Turbo:Database:ConnectionString=...</c> still reaches the configuration.
    /// </summary>
    public static SetupCommandOptions Parse(string[] args)
    {
        string? data = null;
        string? owner = null;
        string? discord = null;
        var noOwner = false;
        var help = false;
        string? error = null;
        var rest = new List<string>();

        for (var i = 1; i < args.Length; i++)
        {
            switch (args[i].ToLowerInvariant())
            {
                case "--data":
                    if (HasValue(args, i))
                        data = args[++i];
                    else
                        error ??= "--data needs what to fill in, such as all.";

                    break;
                case "--owner":
                    if (HasValue(args, i))
                        owner = args[++i];
                    else
                        error ??= "--owner needs a player's name.";

                    break;
                case "--discord":
                    if (HasValue(args, i) && AdminSiteAccounts.IsDiscordId(args[i + 1]))
                        discord = args[++i];
                    else
                        error ??=
                            "--discord needs a Discord user ID, which is digits, not a username. "
                            + AdminSiteAccounts.DISCORD_ID_HELP;

                    break;
                case "--no-owner":
                    noOwner = true;
                    break;
                case "-h":
                case "--help":
                    help = true;
                    break;
                default:
                    rest.Add(args[i]);
                    break;
            }
        }

        if (noOwner && owner is not null)
            error ??= "--owner and --no-owner cannot be used together.";

        if (noOwner && discord is not null)
            error ??= "--discord is the owner's, so it cannot be used with --no-owner.";

        return new SetupCommandOptions(data, owner, discord, noOwner, help, error, [.. rest]);
    }

    /// <summary>
    /// Whether something follows the option at <paramref name="i"/>. One dash is something: a group to
    /// leave out. Blank is not: a script's variable that was never set must not mean "nobody".
    /// </summary>
    private static bool HasValue(string[] args, int i) =>
        i + 1 < args.Length
        && !string.IsNullOrWhiteSpace(args[i + 1])
        && !args[i + 1].StartsWith("--", StringComparison.Ordinal);
}
