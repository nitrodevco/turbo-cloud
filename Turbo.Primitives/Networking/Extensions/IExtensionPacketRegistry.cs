using System;
using System.Collections.Immutable;
using Turbo.Primitives.Packets;

namespace Turbo.Primitives.Networking.Extensions;

/// <summary>
/// Where plugins add parsers, serializers and capabilities to Turbo's protocol, beside the
/// protocol's own. A plugin names its packet and the host gives the name a header from the plugin
/// space (<see cref="ExtensionPackets"/>), so nobody writes a header down: a client is told each
/// name's header as it connects (<c>TurboPluginMessagesMessage</c>). Core is always consulted
/// first, and a core packet never has a header from the plugin space, so a plugin cannot replace
/// one. Each <c>Register*</c> returns a handle that removes the registration; a plugin registers
/// in <c>StartAsync</c> and disposes the handles in <c>StopAsync</c>. See
/// <c>docs/plugin-packets.md</c>.
/// </summary>
public interface IExtensionPacketRegistry
{
    /// <summary>
    /// Every name with a parser or a serializer now, and the header it was given. A name keeps its
    /// header for the life of the process, so a reloaded plugin's packets come back where they
    /// were while nothing took the header since.
    /// </summary>
    ImmutableDictionary<string, int> Headers { get; }

    /// <summary>Raised after a name got its first registration or lost its last.</summary>
    event System.Action? Changed;

    /// <summary>Reads the incoming packets of <paramref name="name"/>'s header.</summary>
    /// <exception cref="ArgumentException">The name is empty.</exception>
    /// <exception cref="InvalidOperationException">
    /// The name already has a parser, or no header is free.
    /// </exception>
    IDisposable RegisterParser(string name, IParser parser);

    /// <summary>
    /// Writes <paramref name="composerType"/> with the serializer <paramref name="serializer"/>
    /// builds for the header <paramref name="name"/> was given: the same header as the name's
    /// parser, when it has one.
    /// </summary>
    /// <exception cref="ArgumentException">
    /// The name is empty, or the serializer built does not write the header it was handed.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// The name or the type already has a serializer, or no header is free.
    /// </exception>
    IDisposable RegisterSerializer(
        string name,
        Type composerType,
        Func<int, ISerializer> serializer
    );

    /// <summary>Lets a client ask for <paramref name="name"/>; see <c>ClientCapabilities.Negotiate</c>.</summary>
    /// <exception cref="ArgumentException">The name is empty or a core capability.</exception>
    /// <exception cref="InvalidOperationException">A plugin already registered the name.</exception>
    IDisposable RegisterCapability(string name);

    bool TryGetParser(int header, out IParser parser);

    bool TryGetSerializer(Type composerType, out ISerializer serializer);

    bool HasCapability(string name);

    /// <summary>The header of <paramref name="name"/>, while it has a parser or a serializer.</summary>
    bool TryGetHeader(string name, out int header);
}
