namespace Turbo.Primitives.Networking.Enums;

/// <summary>Which of the hotel's stored packet manifests a row is.</summary>
public enum PacketManifestSlot
{
    /// <summary>The ids the server speaks.</summary>
    Current = 0,

    /// <summary>
    /// Shuffled ids the server does not speak yet: what the next client build is given, and what
    /// becomes <see cref="Current"/> once that build is live.
    /// </summary>
    Pending = 1,
}
