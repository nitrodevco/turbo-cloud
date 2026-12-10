using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Turbo.Primitives.Networking.Extensions;
using Turbo.Primitives.Networking.Protocol;

namespace Turbo.Protocol;

/// <summary>
/// The header of every packet the server knows, by its name (<see cref="PacketNames"/>), and the
/// revision a client built with those headers names in its hello. Headers are unique among the
/// packets the server reads and among those it writes; the two directions are numbered apart.
/// </summary>
internal sealed class PacketIdMap
{
    private const string MANIFEST_RESOURCE = "Turbo.Protocol.default-manifest.json";
    private const string REVISION_PREFIX = "TURBO-";
    private const int REVISION_HASH_LENGTH = 16;

    /// <summary>How a manifest is written and read: camel-case names, as the client's file has them.</summary>
    public static readonly JsonSerializerOptions JSON = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
    };

    private static readonly PacketManifest DEFAULT_MANIFEST = ReadDefaultManifest();

    /// <summary>
    /// The ids a stock client is built with (<c>default-manifest.json</c>, the file the client
    /// ships): what a hotel speaks until its ids are rotated.
    /// </summary>
    public static PacketIdMap Default { get; } = Reconcile(null);

    private readonly FrozenDictionary<string, int> _incoming;
    private readonly FrozenDictionary<string, int> _outgoing;

    private PacketIdMap(Dictionary<string, int> incoming, Dictionary<string, int> outgoing)
    {
        _incoming = incoming.ToFrozenDictionary(StringComparer.Ordinal);
        _outgoing = outgoing.ToFrozenDictionary(StringComparer.Ordinal);

        var manifest = Manifest(DEFAULT_MANIFEST.Revision);

        // A client built with exactly the stock ids is a stock client, whatever built the map.
        Revision =
            Canonical(manifest) == Canonical(DEFAULT_MANIFEST)
                ? DEFAULT_MANIFEST.Revision
                : REVISION_PREFIX
                    + Convert.ToHexStringLower(
                        SHA256.HashData(Encoding.UTF8.GetBytes(Canonical(manifest)))
                    )[..REVISION_HASH_LENGTH];
    }

    /// <summary>
    /// What a client's hello must name: the default manifest's revision for exactly its ids, and
    /// otherwise a name made from the ids themselves, so two maps never share one.
    /// </summary>
    public string Revision { get; }

    /// <summary>The header of a packet the server reads, by its <see cref="MessageEvent"/> name.</summary>
    public int Incoming(string name) => _incoming[name];

    /// <summary>The header of a packet the server writes, by its <see cref="MessageComposer"/> name.</summary>
    public int Outgoing(string name) => _outgoing[name];

    /// <summary>These ids as a client reads them.</summary>
    public PacketManifest ToManifest() => Manifest(Revision);

    /// <summary>Whether <paramref name="manifest"/> says exactly what <see cref="ToManifest"/> does.</summary>
    public bool Matches(PacketManifest manifest) =>
        manifest.Revision == Revision && Canonical(manifest) == Canonical(ToManifest());

    /// <summary>
    /// The map for the packets the server knows now, keeping what <paramref name="stored"/> gave
    /// each: a packet the server no longer knows loses its entry, and one <paramref name="stored"/>
    /// lacks gets a header nothing in its direction has. While the stored ids are still the
    /// default manifest's, that header is the default manifest's too; once they have been
    /// rotated, or for a packet the default manifest lacks, it is drawn at random. Nothing stored
    /// gives the default manifest's ids.
    /// </summary>
    public static PacketIdMap Reconcile(PacketManifest? stored) =>
        new(
            Reconcile(
                PacketNames.Incoming,
                PacketNames.PINNED_INCOMING,
                stored is null
                    ? null
                    : ServerNames(stored.Outgoing, PacketNames.FromClientOutgoing),
                ServerNames(DEFAULT_MANIFEST.Outgoing, PacketNames.FromClientOutgoing)
            ),
            Reconcile(
                PacketNames.Outgoing,
                PacketNames.PINNED_OUTGOING,
                stored is null
                    ? null
                    : ServerNames(stored.Incoming, PacketNames.FromClientIncoming),
                ServerNames(DEFAULT_MANIFEST.Incoming, PacketNames.FromClientIncoming)
            )
        );

    /// <summary>
    /// A map with a new random header for every packet the server knows but the pinned ones,
    /// which keep the default manifest's.
    /// </summary>
    public static PacketIdMap Rotated() =>
        new(
            Rotated(
                PacketNames.Incoming,
                PacketNames.PINNED_INCOMING,
                ServerNames(DEFAULT_MANIFEST.Outgoing, PacketNames.FromClientOutgoing)
            ),
            Rotated(
                PacketNames.Outgoing,
                PacketNames.PINNED_OUTGOING,
                ServerNames(DEFAULT_MANIFEST.Incoming, PacketNames.FromClientIncoming)
            )
        );

    private static Dictionary<string, int> Rotated(
        FrozenSet<string> known,
        string pinned,
        Dictionary<string, int> defaults
    )
    {
        var ids = new Dictionary<string, int>(StringComparer.Ordinal);
        var used = new HashSet<int>();

        if (defaults.TryGetValue(pinned, out var pinnedId))
        {
            ids[pinned] = pinnedId;
            used.Add(pinnedId);
        }

        foreach (var name in known.Where(x => x != pinned))
            ids[name] = Draw(used);

        return ids;
    }

    private static Dictionary<string, int> Reconcile(
        FrozenSet<string> known,
        string pinned,
        Dictionary<string, int>? stored,
        Dictionary<string, int> defaults
    )
    {
        var ids = new Dictionary<string, int>(StringComparer.Ordinal);
        var used = new HashSet<int>();

        // The pinned packet first: nothing may hold its header, whatever was stored.
        if (defaults.TryGetValue(pinned, out var pinnedId))
        {
            ids[pinned] = pinnedId;
            used.Add(pinnedId);
        }

        foreach (var (name, id) in (stored ?? defaults).OrderBy(x => x.Key, StringComparer.Ordinal))
        {
            if (known.Contains(name) && !ids.ContainsKey(name) && IsHeader(id) && used.Add(id))
                ids[name] = id;
        }

        var stock = ids.All(x => !defaults.TryGetValue(x.Key, out var id) || id == x.Value);
        var missing = known
            .Where(x => !ids.ContainsKey(x))
            .OrderBy(x => x, StringComparer.Ordinal)
            .ToList();

        // The default manifest's headers before any is drawn, so a draw cannot take one.
        foreach (var name in missing)
        {
            if (stock && defaults.TryGetValue(name, out var id) && IsHeader(id) && used.Add(id))
                ids[name] = id;
        }

        foreach (var name in missing)
        {
            if (!ids.ContainsKey(name))
                ids[name] = Draw(used);
        }

        return ids;
    }

    // Below the plugin space: a plugin's own header can then never be a core packet's.
    private static int Draw(HashSet<int> used)
    {
        while (true)
        {
            var id = RandomNumberGenerator.GetInt32(
                1,
                ExtensionPackets.LAST_RESERVED_CORE_HEADER + 1
            );

            if (used.Add(id))
                return id;
        }
    }

    // A core header: on the wire's signed 16 bits and outside the space plugin packets are given
    // theirs from, whatever a stored manifest says.
    private static bool IsHeader(int id) =>
        id is >= 0 and <= short.MaxValue && !ExtensionPackets.IsPluginHeader(id);

    private static Dictionary<string, int> ServerNames(
        IReadOnlyDictionary<string, int> ids,
        Func<string, string> toServerName
    ) => ids.ToDictionary(x => toServerName(x.Key), x => x.Value, StringComparer.Ordinal);

    private PacketManifest Manifest(string revision) =>
        new()
        {
            Revision = revision,
            Incoming = Sorted(_outgoing, PacketNames.ToClientIncoming),
            Outgoing = Sorted(_incoming, PacketNames.ToClientOutgoing),
        };

    // Sorted, so the stored JSON and the client's file read the same from one start to the next.
    private static SortedDictionary<string, int> Sorted(
        FrozenDictionary<string, int> ids,
        Func<string, string> toClientName
    ) => new(ids.ToDictionary(x => toClientName(x.Key), x => x.Value), StringComparer.Ordinal);

    // One line per packet in a fixed order: two manifests with the same ids give the same text.
    private static string Canonical(PacketManifest manifest)
    {
        var text = new StringBuilder();

        foreach (
            var (direction, ids) in new[]
            {
                (nameof(PacketManifest.Incoming), manifest.Incoming),
                (nameof(PacketManifest.Outgoing), manifest.Outgoing),
            }
        )
        {
            foreach (var (name, id) in ids.OrderBy(x => x.Key, StringComparer.Ordinal))
                text.Append(direction).Append(':').Append(name).Append('=').Append(id).Append('\n');
        }

        return text.ToString();
    }

    private static PacketManifest ReadDefaultManifest()
    {
        using var stream = Assembly
            .GetExecutingAssembly()
            .GetManifestResourceStream(MANIFEST_RESOURCE)
            ?? throw new InvalidOperationException($"{MANIFEST_RESOURCE} is not embedded.");

        return JsonSerializer.Deserialize<PacketManifest>(stream, JSON)
            ?? throw new InvalidOperationException($"{MANIFEST_RESOURCE} is empty.");
    }
}
