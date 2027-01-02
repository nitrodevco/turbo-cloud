using Turbo.Primitives.Gamedata.Enums;

namespace Turbo.Primitives.Gamedata.Snapshots;

/// <summary>
/// What a file was found to be, with nothing kept: a library, as the bundle an upload of it would
/// keep, or a gamedata file. Exactly one of <see cref="Kind"/> and <see cref="Gamedata"/> is set.
/// </summary>
public sealed record AssetFileReading
{
    public AssetBundleKind? Kind { get; init; }

    public GamedataFileKind? Gamedata { get; init; }

    /// <summary>The name the bundle would be kept under.</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>The <c>.nitro</c> bundle the library is, converted when it came as another file.</summary>
    public byte[] Bundle { get; init; } = [];

    /// <summary>The hotel has a bundle of that kind and name, which keeping this one replaces.</summary>
    public bool InHotel { get; init; }

    /// <summary>That bundle is this very file. Clothing whose parts the hotel renumbered never is.</summary>
    public bool IsUnchanged { get; init; }

    /// <summary>The name is one of Habbo's: keeping it would replace Habbo's own.</summary>
    public bool IsHabbo { get; init; }
}
