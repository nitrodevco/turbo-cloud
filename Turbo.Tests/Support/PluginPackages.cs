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
    )
    {
        using var memory = new MemoryStream();

        using (var zip = new ZipArchive(memory, ZipArchiveMode.Create, leaveOpen: true))
            foreach (
                var (name, content) in files.Prepend(("manifest.json", Manifest(key, version)))
            )
            {
                using var entry = zip.CreateEntry(name).Open();
                entry.Write(Encoding.UTF8.GetBytes(content));
            }

        return memory.ToArray();
    }
}
