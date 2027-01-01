using System.Buffers;
using System.Buffers.Binary;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Turbo.Database.Entities.Protocol;
using Turbo.Networking.Extensions;
using Turbo.Networking.Package;
using Turbo.Primitives.Messages.Incoming.Handshake;
using Turbo.Primitives.Messages.Outgoing.Handshake;
using Turbo.Primitives.Messages.Outgoing.Room.Furniture;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Networking.Enums;
using Turbo.Primitives.Networking.Extensions;
using Turbo.Primitives.Networking.Features;
using Turbo.Primitives.Networking.Protocol;
using Turbo.Primitives.Packets;
using Turbo.Protocol;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Protocol;

/// <summary>
/// A packet has a name and the hotel's stored manifest gives it a header. The server speaks the
/// stored headers, gives one to a packet the manifest lacks, drops what it no longer knows, and
/// names a revision that follows from the headers: the default manifest's for exactly its ids,
/// its own for any other.
/// </summary>
public class PacketManifestTests
{
    private const string STOCK_REVISION = "WIN63-202609091217-117204808";
    private const string HELLO = "ClientHelloComposer";
    private const string DISCONNECT_REASON = "DisconnectReasonMessage";
    private const string PING = "PingMessage";
    private const string PONG = "PongComposer";
    private const string AUTHENTICATION_OK = "AuthenticationOKMessage";

    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    private readonly MemoryPacketManifestStore _store = new();

    [Fact]
    public void Before_its_manifest_is_read_the_server_speaks_the_default_ids()
    {
        var protocol = PacketHarness.NewProtocol(_store);

        protocol.Revision.Should().Be(STOCK_REVISION);
        protocol.Parsers[4000].Parse(Hello()).Should().BeOfType<ClientHelloMessage>();
        Header<AuthenticationOKMessage>(protocol).Should().Be(731);
    }

    [Fact]
    public async Task A_hotel_with_no_manifest_is_given_the_default_one()
    {
        var protocol = PacketHarness.NewProtocol(_store);

        await protocol.ReloadAsync(Ct);

        var stored = _store.Slots[PacketManifestSlot.Current];

        stored.Revision.Should().Be(STOCK_REVISION);
        stored.Incoming[AUTHENTICATION_OK].Should().Be(731);
        stored.Outgoing[HELLO].Should().Be(4000);
        stored.Incoming.Should().HaveCount(PacketNames.Outgoing.Count);
        stored.Outgoing.Should().HaveCount(PacketNames.Incoming.Count);
        protocol.Revision.Should().Be(STOCK_REVISION);
    }

    [Fact]
    public async Task The_server_speaks_the_stored_ids_and_names_a_revision_of_its_own()
    {
        var stock = PacketIdMap.Default.ToManifest();
        var moved = Store(
            stock,
            incoming: x =>
            {
                x[AUTHENTICATION_OK] = stock.Incoming[PING];
                x[PING] = stock.Incoming[AUTHENTICATION_OK];
            },
            outgoing: x => x[PONG] = 19000
        );
        var protocol = PacketHarness.NewProtocol(_store);

        await protocol.ReloadAsync(Ct);

        Header<AuthenticationOKMessage>(protocol).Should().Be(stock.Incoming[PING]);
        Header<PingMessage>(protocol).Should().Be(stock.Incoming[AUTHENTICATION_OK]);
        protocol.Parsers.Should().ContainKey(19000).And.NotContainKey(stock.Outgoing[PONG]);
        protocol.Revision.Should().StartWith("TURBO-").And.NotBe(STOCK_REVISION);
        _store.Writes.Should().Be(0, "the stored manifest already says what the server speaks");
        moved.Revision.Should().Be(protocol.Revision);
    }

    [Fact]
    public async Task A_shuffle_is_named_for_when_it_was_made_and_keeps_that_name()
    {
        var clock = new ManualTimeProvider(
            new DateTimeOffset(2026, 12, 11, 15, 4, 59, TimeSpan.Zero)
        );
        var protocol = PacketHarness.NewProtocol(_store, clock);

        await protocol.ReloadAsync(Ct);
        var pending = (await protocol.ShuffleAsync(Ct)).Ids;

        pending.Revision.Should().MatchRegex("^TURBO-2612111504-[0-9a-f]{8}$");

        // Brought into use days later, and read again at a later start: the name its client was built with.
        clock.Advance(TimeSpan.FromDays(3));
        (await protocol.ActivatePendingAsync(Ct)).Should().BeTrue();
        protocol.Revision.Should().Be(pending.Revision);

        var restarted = PacketHarness.NewProtocol(_store, clock);

        await restarted.ReloadAsync(Ct);

        restarted.Revision.Should().Be(pending.Revision);

        // The next shuffle has other ids and a later stamp.
        var next = (await protocol.ShuffleAsync(Ct)).Ids;

        next.Revision.Should().StartWith("TURBO-2612141504-");
        next.Revision[^8..].Should().NotBe(pending.Revision[^8..]);
    }

    [Fact]
    public async Task Stored_ids_that_are_not_the_ones_their_revision_names_are_named_anew()
    {
        var clock = new ManualTimeProvider(
            new DateTimeOffset(2026, 12, 11, 9, 30, 0, TimeSpan.Zero)
        );
        var named = Store(PacketIdMap.Default.ToManifest(), outgoing: x => x[PONG] = 19000);

        // A row edited by hand: other ids under the revision a client was built with.
        _store.Slots[PacketManifestSlot.Current] = Changed(named, outgoing: x => x[PONG] = 19001);
        var protocol = PacketHarness.NewProtocol(_store, clock);

        await protocol.ReloadAsync(Ct);

        protocol.Revision.Should().StartWith("TURBO-2612110930-").And.NotBe(named.Revision);
        _store.Slots[PacketManifestSlot.Current].Revision.Should().Be(protocol.Revision);
    }

    [Fact]
    public async Task A_revision_from_before_the_stamp_stays_while_its_ids_do()
    {
        // What a hotel that shuffled earlier holds: the prefix and sixteen digits of the ids' hash.
        var ids = Changed(PacketIdMap.Default.ToManifest(), outgoing: x => x[PONG] = 19000);
        var hash = PacketIdMap.Reconcile(ids, DateTimeOffset.UtcNow).Revision[^8..];
        var canonical = new System.Text.StringBuilder();

        foreach (
            var (direction, map) in new[] { ("Incoming", ids.Incoming), ("Outgoing", ids.Outgoing) }
        )
        foreach (var (name, id) in map.OrderBy(x => x.Key, StringComparer.Ordinal))
            canonical
                .Append(direction)
                .Append(':')
                .Append(name)
                .Append('=')
                .Append(id)
                .Append('\n');

        var unstamped =
            "TURBO-"
            + Convert.ToHexStringLower(
                System.Security.Cryptography.SHA256.HashData(
                    System.Text.Encoding.UTF8.GetBytes(canonical.ToString())
                )
            )[..16];

        unstamped.Should().StartWith("TURBO-" + hash);
        _store.Slots[PacketManifestSlot.Current] = ids with { Revision = unstamped };
        var protocol = PacketHarness.NewProtocol(_store);

        await protocol.ReloadAsync(Ct);

        protocol.Revision.Should().Be(unstamped);
        _store.Writes.Should().Be(0);
    }

    [Fact]
    public async Task The_same_ids_always_name_the_same_revision_and_other_ids_another()
    {
        Store(PacketIdMap.Default.ToManifest(), outgoing: x => x[PONG] = 19000);
        var first = PacketHarness.NewProtocol(_store);
        var second = PacketHarness.NewProtocol(_store);

        await first.ReloadAsync(Ct);
        await second.ReloadAsync(Ct);

        var other = new MemoryPacketManifestStore();
        other.Slots[PacketManifestSlot.Current] = Changed(
            PacketIdMap.Default.ToManifest(),
            outgoing: x => x[PONG] = 19001
        );
        var third = PacketHarness.NewProtocol(other);

        await third.ReloadAsync(Ct);

        second.Revision.Should().Be(first.Revision);
        third.Revision.Should().NotBe(first.Revision);
    }

    [Fact]
    public async Task A_stored_id_from_the_space_plugin_packets_are_given_theirs_from_is_not_spoken()
    {
        Store(PacketIdMap.Default.ToManifest(), incoming: x => x[PING] = 20500);
        var protocol = PacketHarness.NewProtocol(_store);

        await protocol.ReloadAsync(Ct);

        var given = _store.Slots[PacketManifestSlot.Current].Incoming[PING];

        ExtensionPackets.IsPluginHeader(given).Should().BeFalse();
        Header<PingMessage>(protocol).Should().Be(given);
    }

    [Fact]
    public async Task A_stock_manifest_from_when_turbos_own_packets_were_in_the_plugin_space_becomes_the_default_one()
    {
        Store(
            PacketIdMap.Default.ToManifest(),
            incoming: x => x["TurboServerCapabilitiesMessage"] = 30000,
            outgoing: x => x["TurboClientCapabilitiesComposer"] = 30000
        );
        var protocol = PacketHarness.NewProtocol(_store);

        await protocol.ReloadAsync(Ct);

        protocol.Revision.Should().Be(PacketIdMap.Default.Revision);
        _store
            .Slots[PacketManifestSlot.Current]
            .Incoming.Should()
            .Equal(PacketIdMap.Default.ToManifest().Incoming);
    }

    [Fact]
    public async Task A_packet_the_shuffled_manifest_lacks_is_drawn_a_free_id_and_keeps_it()
    {
        var stock = PacketIdMap.Default.ToManifest();
        Store(stock, incoming: x =>
        {
            x[PING] = 19000;
            x.Remove(AUTHENTICATION_OK);
        });
        var protocol = PacketHarness.NewProtocol(_store);

        await protocol.ReloadAsync(Ct);

        var stored = _store.Slots[PacketManifestSlot.Current];
        var drawn = stored.Incoming[AUTHENTICATION_OK];

        drawn.Should().BeInRange(1, ExtensionPackets.LAST_RESERVED_CORE_HEADER);
        stored.Incoming.Values.Should().OnlyHaveUniqueItems();
        Header<AuthenticationOKMessage>(protocol).Should().Be(drawn);
        stored.Revision.Should().Be(protocol.Revision);

        var restarted = PacketHarness.NewProtocol(_store);

        await restarted.ReloadAsync(Ct);

        Header<AuthenticationOKMessage>(restarted).Should().Be(drawn);
        restarted.Revision.Should().Be(protocol.Revision);
        _store.Writes.Should().Be(1, "the second start found nothing to change");
    }

    [Fact]
    public async Task A_packet_the_stock_manifest_lacks_is_given_its_default_id()
    {
        Store(PacketIdMap.Default.ToManifest(), incoming: x => x.Remove(AUTHENTICATION_OK));
        var protocol = PacketHarness.NewProtocol(_store);

        await protocol.ReloadAsync(Ct);

        Header<AuthenticationOKMessage>(protocol).Should().Be(731);
        protocol.Revision.Should().Be(STOCK_REVISION);
        _store.Slots[PacketManifestSlot.Current].Revision.Should().Be(STOCK_REVISION);
    }

    [Fact]
    public async Task A_packet_the_server_no_longer_knows_loses_its_entry()
    {
        Store(
            PacketIdMap.Default.ToManifest(),
            incoming: x => x["RemovedLongAgoMessage"] = 18000,
            outgoing: x => x["RemovedLongAgoComposer"] = 18000
        );
        var protocol = PacketHarness.NewProtocol(_store);

        await protocol.ReloadAsync(Ct);

        var stored = _store.Slots[PacketManifestSlot.Current];

        stored.Incoming.Should().NotContainKey("RemovedLongAgoMessage");
        stored.Outgoing.Should().NotContainKey("RemovedLongAgoComposer");
        protocol.Parsers.Should().NotContainKey(18000);
        protocol.Revision.Should().Be(STOCK_REVISION);
    }

    /// <summary>
    /// The hello is read before the server knows what the client was built with, and the
    /// disconnect reason is what tells a client built with other ids why it is dropped: both keep
    /// the default header whatever the manifest says, and nothing else may hold it.
    /// </summary>
    [Fact]
    public async Task The_hello_and_the_disconnect_reason_keep_their_default_ids()
    {
        var stock = PacketIdMap.Default.ToManifest();
        Store(
            stock,
            incoming: x =>
            {
                x[DISCONNECT_REASON] = 19000;
                x[PING] = stock.Incoming[DISCONNECT_REASON];
            },
            outgoing: x =>
            {
                x[HELLO] = 19000;
                x[PONG] = stock.Outgoing[HELLO];
            }
        );
        var protocol = PacketHarness.NewProtocol(_store);

        await protocol.ReloadAsync(Ct);

        var stored = _store.Slots[PacketManifestSlot.Current];

        protocol
            .Parsers[stock.Outgoing[HELLO]]
            .Parse(Hello())
            .Should()
            .BeOfType<ClientHelloMessage>();
        Header<DisconnectReasonEventMessageComposer>(protocol)
            .Should()
            .Be(stock.Incoming[DISCONNECT_REASON]);
        stored.Outgoing[HELLO].Should().Be(stock.Outgoing[HELLO]);
        stored.Outgoing[PONG].Should().NotBe(stock.Outgoing[HELLO]);
        stored.Incoming[PING].Should().NotBe(stock.Incoming[DISCONNECT_REASON]);
        stored.Incoming.Values.Should().OnlyHaveUniqueItems();
        stored.Outgoing.Values.Should().OnlyHaveUniqueItems();
    }

    /// <summary>
    /// The encoder indexes the feature serializers once. A reload replaces them, and a session
    /// that named a feature must then be written with the new header, not the indexed one.
    /// </summary>
    [Fact]
    public async Task A_feature_layout_is_written_with_the_header_of_the_manifest_read_last()
    {
        const string PRESETS = "RoomDimmerPresetsMessage";

        var stock = PacketIdMap.Default.ToManifest();
        var protocol = PacketHarness.NewProtocol(_store);
        var encoder = new PackageEncoder(
            protocol,
            new ExtensionPacketRegistry(),
            new ComposerPayloadCache(),
            NullLogger<PackageEncoder>.Instance
        );
        var session = FeatureSession(ClientFeatures.ROOM_DIMMER_LIGHTS);

        WrittenHeader(encoder, session).Should().Be(stock.Incoming[PRESETS]);

        Store(stock, incoming: x => x[PRESETS] = 19000);
        await protocol.ReloadAsync(Ct);

        WrittenHeader(encoder, session).Should().Be(19000);
    }

    [Fact]
    public void The_default_manifest_names_only_packets_the_server_knows_each_with_its_own_id()
    {
        var manifest = PacketIdMap.Default.ToManifest();

        manifest.Incoming.Values.Should().OnlyHaveUniqueItems();
        manifest.Outgoing.Values.Should().OnlyHaveUniqueItems();
        manifest
            .Incoming.Keys.Select(PacketNames.FromClientIncoming)
            .Order(StringComparer.Ordinal)
            .Should()
            .Equal(PacketNames.Outgoing.Order(StringComparer.Ordinal));
        manifest
            .Outgoing.Keys.Select(PacketNames.FromClientOutgoing)
            .Order(StringComparer.Ordinal)
            .Should()
            .Equal(PacketNames.Incoming.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task The_database_keeps_one_manifest_per_slot()
    {
        var db = new InMemoryDb();
        var store = new PacketManifestStore(db);
        var stock = PacketIdMap.Default.ToManifest();
        var moved = Changed(stock, outgoing: x => x[PONG] = 19000) with { Revision = "TURBO-1" };

        (await store.ReadAsync(PacketManifestSlot.Current, Ct)).Should().BeNull();

        await store.WriteAsync(PacketManifestSlot.Current, new(stock, "a pair"), Ct);
        await store.WriteAsync(PacketManifestSlot.Current, new(moved, "another"), Ct);

        var read = await store.ReadAsync(PacketManifestSlot.Current, Ct);

        read!.KeyPair.Should().Be("another");
        read.Manifest.Revision.Should().Be("TURBO-1");
        read.Manifest.Outgoing.Should().BeEquivalentTo(moved.Outgoing);
        read.Manifest.Incoming.Should().BeEquivalentTo(moved.Incoming);

        await using var dbCtx = await db.CreateDbContextAsync(Ct);

        dbCtx.PacketManifests.Should().ContainSingle().Which.Revision.Should().Be("TURBO-1");
    }

    /// <summary>
    /// A row that does not read is not "no manifest": answering null would draw new ids over a
    /// rotated hotel's own and cut off every client built with them.
    /// </summary>
    [Fact]
    public async Task A_stored_manifest_that_does_not_read_stops_the_start()
    {
        var db = new InMemoryDb();

        await using (var dbCtx = await db.CreateDbContextAsync(Ct))
        {
            dbCtx.PacketManifests.Add(
                new PacketManifestEntity
                {
                    Slot = PacketManifestSlot.Current,
                    Revision = "TURBO-1",
                    Manifest = "{ not json",
                }
            );
            await dbCtx.SaveChangesAsync(Ct);
        }

        var protocol = PacketHarness.NewProtocol(new PacketManifestStore(db));

        (
            await protocol
                .Invoking(x => x.ReloadAsync(Ct))
                .Should()
                .ThrowAsync<InvalidOperationException>()
        ).WithMessage("*packet_manifests*");
        protocol.Revision.Should().Be(STOCK_REVISION);
    }

    private PacketManifest Store(
        PacketManifest source,
        Action<Dictionary<string, int>>? incoming = null,
        Action<Dictionary<string, int>>? outgoing = null
    )
    {
        // The revision a store holds is whatever was written with the ids; what the server
        // names comes from the ids, so the test's copy takes it from the map it describes.
        var changed = Changed(source, incoming, outgoing);
        var manifest = PacketIdMap.Reconcile(changed, DateTimeOffset.UtcNow).Matches(changed)
            ? changed
            : changed with
            {
                Revision = PacketIdMap.Reconcile(changed, DateTimeOffset.UtcNow).Revision,
            };

        _store.Slots[PacketManifestSlot.Current] = manifest;

        return manifest;
    }

    private static PacketManifest Changed(
        PacketManifest source,
        Action<Dictionary<string, int>>? incoming = null,
        Action<Dictionary<string, int>>? outgoing = null
    )
    {
        var changedIncoming = new Dictionary<string, int>(source.Incoming);
        var changedOutgoing = new Dictionary<string, int>(source.Outgoing);

        incoming?.Invoke(changedIncoming);
        outgoing?.Invoke(changedOutgoing);

        return source with
        {
            Incoming = changedIncoming,
            Outgoing = changedOutgoing,
        };
    }

    private static int Header<T>(IPacketProtocol protocol) =>
        protocol.Serializers[typeof(T)].Header;

    private static ClientPacket Hello() =>
        new(
            0,
            PacketHarness.Payload(w => w.String(STOCK_REVISION).String("FLASH34").Int(4).Int(2))
        );

    private static ISessionContext FeatureSession(params string[] features)
    {
        var fakes = new Fakes();

        fakes.Handlers["get_CryptoOut"] = _ => null;
        fakes.Handlers["get_ClientFeatures"] = _ => ClientFeatures.Known(features);

        return fakes.Create<ISessionContext>("session");
    }

    private static int WrittenHeader(PackageEncoder encoder, ISessionContext session)
    {
        var writer = new ArrayBufferWriter<byte>();

        encoder.Encode(
            writer,
            session,
            new RoomDimmerPresetsMessageComposer
            {
                ItemId = 51,
                IsOn = true,
                SelectedPresetId = 1,
                Presets = [],
            }
        );

        return BinaryPrimitives.ReadInt16BigEndian(writer.WrittenSpan[4..]);
    }
}
