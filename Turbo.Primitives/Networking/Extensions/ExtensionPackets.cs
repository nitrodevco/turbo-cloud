namespace Turbo.Primitives.Networking.Extensions;

/// <summary>
/// How the header space is shared, so a plugin's packet and a core packet can never have the same
/// header without either side asking the other. A header is a signed 16-bit value on the wire, so
/// the space is 0-32767. A core packet's header comes from the hotel's manifest and is at or
/// below <see cref="LAST_RESERVED_CORE_HEADER"/>, whether the default manifest names it or the
/// server draws it. The host gives a plugin's packet a header from everything above
/// (<see cref="IExtensionPacketRegistry"/>); no plugin chooses one.
/// </summary>
public static class ExtensionPackets
{
    /// <summary>The last header a core packet may have.</summary>
    public const int LAST_RESERVED_CORE_HEADER = 19999;

    /// <summary>The first header a plugin's packet may be given.</summary>
    public const int FIRST_PLUGIN_HEADER = 20000;

    /// <summary>The last header a plugin's packet may be given: the top of the signed 16-bit wire header.</summary>
    public const int LAST_PLUGIN_HEADER = short.MaxValue;

    /// <summary>Whether <paramref name="header"/> is one a plugin's packet may be given.</summary>
    public static bool IsPluginHeader(int header) =>
        header is >= FIRST_PLUGIN_HEADER and <= LAST_PLUGIN_HEADER;
}
