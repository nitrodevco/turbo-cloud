using System;
using System.Collections.Generic;

namespace Turbo.Plugins;

/// <summary>What <c>Turbo.Main check-plugins</c> was asked, and what is left over for the host's configuration.</summary>
public sealed record PluginCheckCommandOptions(
    string? KnownPath,
    string? OutPath,
    bool Help,
    string? Error,
    string[] HostArgs
);

/// <summary>The command line of <c>Turbo.Main check-plugins</c>.</summary>
public static class PluginCheckCommandLine
{
    public const string COMMAND = "check-plugins";

    public const string USAGE =
        "Usage: Turbo.Main check-plugins [--known <file>] [--out <file>]\n"
        + "  (no option)     compile every plugin that is turned on against this version, and load none;\n"
        + "                  exit 0 when this version takes them all, 2 when not, 1 when it can't be checked\n"
        + "  --known <file>  leave out the plugins in this file, which an earlier --out wrote\n"
        + "  --out <file>    write each plugin it doesn't take on a line: key@version, a tab, and why";

    public static bool IsCheckCommand(string[] args) =>
        args.Length > 0 && string.Equals(args[0], COMMAND, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Reads the options after the command. Anything it does not recognise is left in
    /// <see cref="PluginCheckCommandOptions.HostArgs"/>, for the configuration.
    /// </summary>
    public static PluginCheckCommandOptions Parse(string[] args)
    {
        var help = false;
        string? known = null;
        string? outPath = null;
        string? error = null;
        var rest = new List<string>();

        for (var i = 1; i < args.Length; i++)
        {
            var option = args[i].ToLowerInvariant();

            switch (option)
            {
                case "-h":
                case "--help":
                    help = true;
                    break;
                case "--known":
                case "--out":
                    if (i + 1 >= args.Length || args[i + 1].StartsWith('-'))
                        error = $"{option} needs a file.";
                    else if (option == "--known")
                        known = args[++i];
                    else
                        outPath = args[++i];

                    break;
                default:
                    rest.Add(args[i]);
                    break;
            }
        }

        return new PluginCheckCommandOptions(known, outPath, help, error, [.. rest]);
    }
}
