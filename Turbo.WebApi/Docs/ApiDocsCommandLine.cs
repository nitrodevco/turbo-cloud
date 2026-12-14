using System;
using System.Collections.Generic;

namespace Turbo.WebApi.Docs;

/// <summary>The command line of <c>Turbo.Main api-docs</c>, which writes the hotel's API document and exits.</summary>
public static class ApiDocsCommandLine
{
    public const string COMMAND = "api-docs";

    public const string USAGE =
        "Usage: Turbo.Main api-docs --out <file>\n"
        + "  --out <file>  write the public API's OpenAPI document there, from the routes as they are mapped,\n"
        + "                and the page of it beside it (<file>'s name, ending .html)";

    public static bool IsApiDocsCommand(string[] args) =>
        args.Length > 0 && string.Equals(args[0], COMMAND, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Reads the options after the command. Anything it does not recognise is left in
    /// <see cref="ApiDocsCommandOptions.HostArgs"/> for the host's configuration.
    /// </summary>
    public static ApiDocsCommandOptions Parse(string[] args)
    {
        var help = false;
        string? outPath = null;
        string? error = null;
        var rest = new List<string>();

        for (var i = 1; i < args.Length; i++)
        {
            switch (args[i].ToLowerInvariant())
            {
                case "-h":
                case "--help":
                    help = true;
                    break;
                case "--out":
                    if (i + 1 < args.Length && !args[i + 1].StartsWith('-'))
                        outPath = args[++i];
                    else
                        error = "--out needs a file to write.";

                    break;
                default:
                    rest.Add(args[i]);
                    break;
            }
        }

        if (outPath is null && !help)
            error ??= "--out <file> says where the document is written.";

        return new ApiDocsCommandOptions(outPath, help, error, [.. rest]);
    }
}
