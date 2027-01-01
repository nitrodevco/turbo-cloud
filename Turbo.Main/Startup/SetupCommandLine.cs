using System;
using System.Collections.Generic;

namespace Turbo.Main.Startup;

/// <summary>The command line of <c>Turbo.Main setup</c>.</summary>
internal static class SetupCommandLine
{
    public const string COMMAND = "setup";

    public const string USAGE =
        "Usage: Turbo.Main setup [--data <groups>] [--hotel <file> | --addresses <file>]\n"
        + "                        [--client <file>] [--owner | --no-owner]\n"
        + "  Gets a new hotel ready: makes its tables, fills in what a hotel starts with, and hands\n"
        + "  you the link to make your account on, which owns the hotel.\n"
        + "  It can be run again: it fills only empty tables, and removes nothing.\n"
        + "  --data <groups>  what to fill in, with commas between: all, none, the ones to have\n"
        + "                   (permissions,pets) or the ones to leave out (-quests,-campaigns);\n"
        + "                   asked for without it\n"
        + "  --hotel <file>   where the hotel is, for its client: see docs/installation.md\n"
        + "  --addresses <file>\n"
        + "                   the same for a hotel that has other addresses now, and nothing else\n"
        + "                   that changed\n"
        + "  --client <file>  have the running server build its client and publish it: what from and\n"
        + "                   where to, unless the admin panel has others\n"
        + "  --owner          hand out an owner's link although the hotel has an owner\n"
        + "  --no-owner       hand out none";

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
        string? hotel = null;
        string? addresses = null;
        string? client = null;
        var owner = false;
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
                case "--hotel":
                    if (HasValue(args, i))
                        hotel = args[++i];
                    else
                        error ??= "--hotel needs a file.";

                    break;
                case "--addresses":
                    if (HasValue(args, i))
                        addresses = args[++i];
                    else
                        error ??= "--addresses needs a file.";

                    break;
                case "--client":
                    if (HasValue(args, i))
                        client = args[++i];
                    else
                        error ??= "--client needs a file.";

                    break;
                case "--owner":
                    owner = true;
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

        if (noOwner && owner)
            error ??= "--owner and --no-owner cannot be used together.";

        if (hotel is not null && addresses is not null)
            error ??= "--hotel and --addresses cannot be used together.";

        return new SetupCommandOptions(
            data,
            hotel ?? addresses,
            addresses is not null,
            client,
            owner ? SetupOwnerLink.Always
                : noOwner ? SetupOwnerLink.Never
                : SetupOwnerLink.WhenNobodyIs,
            help,
            error,
            [.. rest]
        );
    }

    /// <summary>
    /// Whether something follows the option at <paramref name="i"/>. One dash is something: a group to
    /// leave out. Blank is not: a script's variable that was never set must not mean "nothing".
    /// </summary>
    private static bool HasValue(string[] args, int i) =>
        i + 1 < args.Length
        && !string.IsNullOrWhiteSpace(args[i + 1])
        && !args[i + 1].StartsWith("--", StringComparison.Ordinal);
}
