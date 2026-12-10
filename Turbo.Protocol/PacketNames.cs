using System;
using System.Collections.Frozen;
using System.Linq;
using System.Reflection;

namespace Turbo.Protocol;

/// <summary>
/// The packets the server knows, by name, and how its names read in a client's manifest. The
/// server names a packet from its own side (<c>ClientHelloMessageEvent</c> is read,
/// <c>AuthenticationOKMessageComposer</c> is written); a manifest names it from the client's
/// (<c>ClientHelloComposer</c> is sent, <c>AuthenticationOKMessage</c> is received).
/// </summary>
internal static class PacketNames
{
    private const string EVENT_SUFFIX = "MessageEvent";
    private const string COMPOSER_SUFFIX = "MessageComposer";
    private const string CLIENT_COMPOSER_SUFFIX = "Composer";
    private const string CLIENT_MESSAGE_SUFFIX = "Message";

    /// <summary>Every packet the server reads: the constants of <see cref="MessageEvent"/>.</summary>
    public static readonly FrozenSet<string> Incoming = Constants(typeof(MessageEvent));

    /// <summary>Every packet the server writes: the constants of <see cref="MessageComposer"/>.</summary>
    public static readonly FrozenSet<string> Outgoing = Constants(typeof(MessageComposer));

    /// <summary>
    /// The packet a client sends before the server knows what it was built with. Its header is
    /// the default manifest's in every map, or no hello could be read.
    /// </summary>
    public const string PINNED_INCOMING = MessageEvent.ClientHelloMessageEvent;

    /// <summary>
    /// The packet that tells a client built with other ids why it is dropped. Its header is the
    /// default manifest's in every map, so that client can read it.
    /// </summary>
    public const string PINNED_OUTGOING = MessageComposer.DisconnectReasonMessageComposer;

    /// <summary>A packet the server reads, as the client that sends it names it.</summary>
    public static string ToClientOutgoing(string incoming) =>
        Swap(incoming, EVENT_SUFFIX, CLIENT_COMPOSER_SUFFIX);

    /// <summary>A packet the server writes, as the client that receives it names it.</summary>
    public static string ToClientIncoming(string outgoing) =>
        Swap(outgoing, COMPOSER_SUFFIX, CLIENT_MESSAGE_SUFFIX);

    /// <summary>The server's name of a packet a client sends.</summary>
    public static string FromClientOutgoing(string name) =>
        Swap(name, CLIENT_COMPOSER_SUFFIX, EVENT_SUFFIX);

    /// <summary>The server's name of a packet a client receives.</summary>
    public static string FromClientIncoming(string name) =>
        Swap(name, CLIENT_MESSAGE_SUFFIX, COMPOSER_SUFFIX);

    // A name without the suffix is no packet's: it is returned as it is and matches nothing.
    private static string Swap(string name, string suffix, string replacement) =>
        name.EndsWith(suffix, StringComparison.Ordinal)
            ? string.Concat(name.AsSpan(0, name.Length - suffix.Length), replacement)
            : name;

    private static FrozenSet<string> Constants(Type type) =>
        type.GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(x => x.IsLiteral && x.FieldType == typeof(string))
            .Select(x => (string)x.GetRawConstantValue()!)
            .ToFrozenSet(StringComparer.Ordinal);
}
