using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace Turbo.Operations.Updates;

/// <summary>
/// The files the server and its updater leave each other (<c>Turbo:Updates:Directory</c>). The scripts in
/// <c>scripts/ploi</c> and <c>scripts/linux</c> have the same names.
/// </summary>
internal static class UpdateFolder
{
    /// <summary>A script's request for a restart with a countdown: <c>&lt;id&gt; update|restart auto|asked</c>.</summary>
    public const string RESTART = "restart";

    /// <summary>
    /// What became of it: <c>&lt;id&gt; counting &lt;unix time it ends&gt;</c>, <c>&lt;id&gt; called-off</c> or
    /// <c>&lt;id&gt; refused &lt;why&gt;</c>.
    /// </summary>
    public const string RESTART_ANSWER = "restart.answer";

    /// <summary>What staff ask of the updater in the panel.</summary>
    public const string REQUEST = "request.json";

    /// <summary>Whether the hotel updates by itself, and when.</summary>
    public const string SETTINGS = "settings.json";

    /// <summary>What the updater says of the hotel's versions and of the last update.</summary>
    public const string STATUS = "status.json";

    /// <summary>The step of the update under way, in one word.</summary>
    public const string STEP = "step";

    /// <summary>What each update wrote.</summary>
    public const string LOGS = "logs";

    /// <summary>A file's text, or null when there is none.</summary>
    public static async Task<string?> ReadAsync(string folder, string name, CancellationToken ct)
    {
        try
        {
            return await File.ReadAllTextAsync(Path.Combine(folder, name), ct)
                .ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }
    }

    /// <summary>Writes a file whole: who reads it meanwhile sees the old one or the new one.</summary>
    public static async Task WriteAsync(
        string folder,
        string name,
        string text,
        CancellationToken ct
    )
    {
        var path = Path.Combine(folder, name);
        var partial = $"{path}.server";

        Directory.CreateDirectory(folder);
        await File.WriteAllTextAsync(partial, text, ct).ConfigureAwait(false);
        File.Move(partial, path, overwrite: true);
    }

    public static void Delete(string folder, string name)
    {
        if (Directory.Exists(folder))
            File.Delete(Path.Combine(folder, name));
    }
}
