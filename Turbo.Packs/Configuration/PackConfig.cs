using Turbo.Primitives.Settings;

namespace Turbo.Packs.Configuration;

/// <summary>The hotel's content packs (<c>docs/packs.md</c>).</summary>
public class PackConfig
{
    public const string SECTION_NAME = "Turbo:Packs";

    /// <summary>
    /// The folder the files of each installed pack are kept in, its latest version only: the
    /// items of a pack that wait for something the hotel lacks are given from them. A relative
    /// path is under the server's own folder.
    /// </summary>
    [StartupSetting]
    public string Directory { get; init; } = "packs";

    /// <summary>The largest pack the panel takes, packed and unpacked, in bytes.</summary>
    public long MaxUploadBytes { get; init; } = 256 * 1024 * 1024;
}
