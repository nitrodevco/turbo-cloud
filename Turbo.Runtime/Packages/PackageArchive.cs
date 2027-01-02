using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Turbo.Runtime.Packages;

/// <summary>
/// The zip staff upload to install something (a plugin, a content pack): a file at its root,
/// <paramref name="marker"/>, makes it one, and it may lie in the zip's one top folder. What it
/// holds is never trusted: it is read up to <paramref name="maxBytes"/>, packed and unpacked,
/// and a name that climbs out of its folder refuses the whole package.
/// </summary>
/// <param name="marker">The file that says what the zip is (<c>manifest.json</c>).</param>
/// <param name="maxBytes">The most the zip, and what it unpacks to, may take.</param>
/// <param name="others">What to tell staff of a zip of another kind, by the file that marks that kind.</param>
public sealed class PackageArchive(
    string marker,
    long maxBytes,
    params (string Marker, string Refusal)[] others
)
{
    private const int CHUNK_BYTES = 81920;

    /// <summary>
    /// The smallest zip there is: an empty one's closing record. An upload's stream throws when
    /// it is asked to look for that record before its own start.
    /// </summary>
    private const int SMALLEST_BYTES = 22;
    private const string NO_ZIP = "The package isn't a zip file.";

    /// <summary>
    /// Unpacks the package into <paramref name="folder"/>, which it makes; the reason to refuse
    /// it, in words for staff, or null when it is there.
    /// </summary>
    public async Task<string?> UnpackAsync(Stream package, string folder, CancellationToken ct)
    {
        // An upload lies in a file by now and is read from it; only what can't be read twice is
        // taken into memory, up to the limit.
        using var buffer = new MemoryStream();

        if (!package.CanSeek)
        {
            var chunk = new byte[CHUNK_BYTES];
            int read;

            while (
                buffer.Length <= maxBytes
                && (read = await package.ReadAsync(chunk, ct).ConfigureAwait(false)) > 0
            )
                await buffer.WriteAsync(chunk.AsMemory(0, read), ct).ConfigureAwait(false);

            buffer.Position = 0;
            package = buffer;
        }

        if (package.Length > maxBytes)
            return $"The package is larger than {maxBytes / (1024 * 1024)} MB.";

        if (package.Length < SMALLEST_BYTES)
            return NO_ZIP;

        ZipArchive zip;

        try
        {
            zip = new ZipArchive(package, ZipArchiveMode.Read, leaveOpen: true);
        }
        catch (InvalidDataException)
        {
            return NO_ZIP;
        }

        using (zip)
            try
            {
                return await ExtractAsync(zip, folder, ct).ConfigureAwait(false);
            }
            catch (InvalidDataException)
            {
                return "The package is damaged: one of its files can't be unpacked.";
            }
    }

    private async Task<string?> ExtractAsync(ZipArchive zip, string folder, CancellationToken ct)
    {
        var files = zip.Entries.Where(e => !string.IsNullOrEmpty(e.Name)).ToList();

        if (files.Sum(e => e.Length) > maxBytes)
            return $"The package unpacks to more than {maxBytes / (1024 * 1024)} MB.";

        var names = files.Select(e => e.FullName.Replace('\\', '/')).ToList();

        if (RootOf(names, marker) is not { } root)
            return others.FirstOrDefault(x => RootOf(names, x.Marker) is not null).Refusal
                ?? $"The package has no {marker} at its root.";

        Directory.CreateDirectory(folder);

        var full = Path.GetFullPath(folder) + Path.DirectorySeparatorChar;

        foreach (var entry in files)
        {
            var relative = entry.FullName.Replace('\\', '/')[root.Length..];
            var path = Path.GetFullPath(Path.Combine(folder, relative));

            // A name that climbs out of the folder ("../") is refused, whatever else is in it.
            if (!path.StartsWith(full, StringComparison.OrdinalIgnoreCase))
                return $"The package has a file outside its folder: {entry.FullName}.";

            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var source = await entry.OpenAsync(ct).ConfigureAwait(false);
            await using var sourceScope = source.ConfigureAwait(false);
            var file = File.Create(path);
            await using var fileScope = file.ConfigureAwait(false);
            await source.CopyToAsync(file, ct).ConfigureAwait(false);
        }

        return null;
    }

    /// <summary>"" when the file is at the zip's root, "top/" when it is in its one top folder; null for neither.</summary>
    private static string? RootOf(List<string> names, string file)
    {
        if (names.Contains(file, StringComparer.OrdinalIgnoreCase))
            return string.Empty;

        var tops = names.Select(n => n.Split('/')[0]).Distinct().ToList();

        return
            tops.Count == 1 && names.Contains($"{tops[0]}/{file}", StringComparer.OrdinalIgnoreCase)
            ? tops[0] + "/"
            : null;
    }
}
