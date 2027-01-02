using System;
using System.IO;
using System.Text.Json;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Turbo.Packs.Configuration;
using Turbo.Primitives.Packs;

namespace Turbo.Packs.Installing;

/// <summary>
/// The files of the packs the hotel has, one folder each by its key under
/// <see cref="PackConfig.Directory"/>, the latest version only: an item that waits is given from
/// them, and a domain reads from them what a pack says of rows the hotel makes later.
/// </summary>
internal sealed class PackStore(
    IOptions<PackConfig> config,
    IHostEnvironment environment,
    ILogger<PackStore> logger
)
{
    /// <summary>The folder of a pack that holds its content.</summary>
    public const string CONTENT = "content";

    /// <summary>What a folder on its way in or out is called: no pack's key starts with a dot.</summary>
    private const string PASSING = ".pack-";

    private static readonly JsonSerializerOptions JSON = new(JsonSerializerDefaults.Web)
    {
        AllowTrailingCommas = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        WriteIndented = true,
    };

    private readonly string _root = Path.GetFullPath(
        config.Value.Directory,
        environment.ContentRootPath
    );

    /// <summary>The folder of the pack's files; null when the server has none of it.</summary>
    public string? FolderOf(string packKey)
    {
        var folder = Path.Combine(_root, packKey);

        return File.Exists(Path.Combine(folder, PackManifest.FILE)) ? folder : null;
    }

    /// <summary>
    /// The manifest of the unpacked pack in <paramref name="folder"/>. Throws
    /// <see cref="ArgumentException"/>, in words for staff, when it can't be one.
    /// </summary>
    public static PackManifest ReadManifest(string folder)
    {
        var path = Path.Combine(folder, PackManifest.FILE);

        // The zip's names are matched in any case; the folder's may not be.
        if (!File.Exists(path))
            throw new ArgumentException($"The pack's {PackManifest.FILE} is written in lowercase.");

        ManifestFile? file;

        try
        {
            file = JsonSerializer.Deserialize<ManifestFile>(File.ReadAllText(path), JSON);
        }
        catch (JsonException ex)
        {
            throw new ArgumentException($"{PackManifest.FILE} can't be read: {ex.Message}", ex);
        }

        return PackManifest.Create(file?.Key, file?.Name, file?.Version, file?.Author);
    }

    /// <summary>The <c>pack.json</c> of <paramref name="manifest"/>.</summary>
    public static byte[] WriteManifest(PackManifest manifest) =>
        JsonSerializer.SerializeToUtf8Bytes(
            new ManifestFile(manifest.Key, manifest.Name, manifest.Version, manifest.Author),
            JSON
        );

    /// <summary>
    /// Keeps the files in <paramref name="from"/> as the pack's, in place of those it had. They
    /// are copied beside the folder first and then take its name, so the pack has either
    /// version's files whole, whatever stops the copy.
    /// </summary>
    public void Keep(string packKey, string from)
    {
        var passing = PASSING + Guid.NewGuid().ToString("N");
        var arriving = Path.Combine(_root, passing);
        var leaving = Path.Combine(_root, $"{passing}-old");
        var folder = Path.Combine(_root, packKey);

        Directory.CreateDirectory(arriving);

        try
        {
            foreach (var file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
            {
                var to = Path.Combine(arriving, Path.GetRelativePath(from, file));

                Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                File.Copy(file, to);
            }

            var replaces = Directory.Exists(folder);

            if (replaces)
                Directory.Move(folder, leaving);

            try
            {
                Directory.Move(arriving, folder);
            }
            catch when (replaces)
            {
                Directory.Move(leaving, folder);

                throw;
            }
        }
        finally
        {
            Delete(arriving);
            Delete(leaving);
        }
    }

    /// <summary>Deletes a folder on its way out. One that stays is only in the way: the pack's own files are in place by then.</summary>
    private void Delete(string folder)
    {
        try
        {
            if (Directory.Exists(folder))
                Directory.Delete(folder, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(ex, "Could not delete the pack folder {Folder}", folder);
        }
    }

    /// <summary>A <c>pack.json</c> as it is written, before anything is known to be there.</summary>
    private sealed record ManifestFile(string? Key, string? Name, string? Version, string? Author);
}
