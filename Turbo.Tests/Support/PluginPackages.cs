using System.IO.Compression;
using System.Text;
using System.Text.Json;

namespace Turbo.Tests.Support;

/// <summary>A data plugin as staff upload it: a zip of its manifest and its files.</summary>
internal static class PluginPackages
{
    /// <summary>The <c>manifest.json</c> of the plugin <paramref name="key"/> at one version.</summary>
    public static string Manifest(string key, string version) =>
        JsonSerializer.Serialize(
            new
            {
                Name = key,
                Key = key,
                Version = version,
                Author = "Staff",
            }
        );

    /// <summary>The package of the plugin <paramref name="key"/> at one version, each file under its path in the plugin's folder.</summary>
    public static byte[] Zip(
        string key,
        string version,
        params (string Name, string Content)[] files
    ) => Zip(key, version, [.. files.Select(x => (x.Name, Encoding.UTF8.GetBytes(x.Content)))]);

    /// <summary>The same of files that are not all text: a picture beside the list that names it.</summary>
    public static byte[] Zip(string key, string version, params (string Name, byte[] Data)[] files)
    {
        using var memory = new MemoryStream();

        using (var zip = new ZipArchive(memory, ZipArchiveMode.Create, leaveOpen: true))
            foreach (
                var (name, data) in files.Prepend(
                    ("manifest.json", Encoding.UTF8.GetBytes(Manifest(key, version)))
                )
            )
            {
                using var entry = zip.CreateEntry(name).Open();
                entry.Write(data);
            }

        return memory.ToArray();
    }
}
