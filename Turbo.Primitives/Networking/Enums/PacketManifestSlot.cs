namespace Turbo.Primitives.Networking.Enums;

/// <summary>Which of the hotel's stored packet manifests a row is.</summary>
public enum PacketManifestSlot
{
    /// <summary>The ids the server speaks.</summary>
    Current = 0,

    /// <summary>
    /// Shuffled ids the server does not speak yet: the ones of the client being published, which
    /// become <see cref="Current"/> once it is at every target. Those of a deploy that failed stay
    /// here unused until the next one draws others.
    /// </summary>
    Pending = 1,
}
