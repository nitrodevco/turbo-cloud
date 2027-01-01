using System;
using System.Collections.Generic;

namespace Turbo.Database.Backups;

/// <summary>What <c>Turbo.Main backup</c> or <c>restore</c> was asked, and what is left over for the host's configuration.</summary>
public sealed record BackupCommandOptions(
    bool Restore,
    string Path,
    bool Check,
    bool Help,
    string? Error,
    string[] HostArgs
);

/// <summary>The command lines of <c>Turbo.Main backup</c> and <c>Turbo.Main restore</c>.</summary>
public static class BackupCommandLine
{
    public const string BACKUP = "backup";
    public const string RESTORE = "restore";

    public const string USAGE =
        "Usage: Turbo.Main backup <file> [--check]\n"
        + "       Turbo.Main restore <file>\n"
        + "  backup <file>   write every table of the hotel's database to a new file, compressed when it ends in .gz\n"
        + "  --check         only say whether the disk has room for it; exit 0 when it has, 1 when not\n"
        + "  restore <file>  put the database back as that file has it. Stop the hotel first: what changed since\n"
        + "                  the backup is lost, and so are tables it doesn't have";

    public static bool IsBackupCommand(string[] args) =>
        args.Length > 0
        && (
            string.Equals(args[0], BACKUP, StringComparison.OrdinalIgnoreCase)
            || string.Equals(args[0], RESTORE, StringComparison.OrdinalIgnoreCase)
        );

    /// <summary>
    /// Reads what follows the command: the file first. Anything it does not recognise is left in
    /// <see cref="BackupCommandOptions.HostArgs"/>, for the configuration.
    /// </summary>
    public static BackupCommandOptions Parse(string[] args)
    {
        var restore = string.Equals(args[0], RESTORE, StringComparison.OrdinalIgnoreCase);
        var path = string.Empty;
        var check = false;
        var help = false;
        var rest = new List<string>();

        for (var i = 1; i < args.Length; i++)
        {
            switch (args[i].ToLowerInvariant())
            {
                case "--check":
                    check = true;
                    break;
                case "-h":
                case "--help":
                    help = true;
                    break;
                default:
                    if (path.Length == 0 && !args[i].StartsWith('-'))
                        path = args[i];
                    else
                        rest.Add(args[i]);

                    break;
            }
        }

        var error =
            path.Length == 0 && !help ? $"{(restore ? RESTORE : BACKUP)} needs a file."
            : restore && check ? "--check goes with backup."
            : null;

        return new BackupCommandOptions(restore, path, check, help, error, [.. rest]);
    }
}
