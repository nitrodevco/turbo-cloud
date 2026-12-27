using System.Text;
using FluentAssertions;
using Org.BouncyCastle.Crypto.Encodings;
using Org.BouncyCastle.Crypto.Engines;
using Org.BouncyCastle.Crypto.Parameters;
using Org.BouncyCastle.Utilities.Encoders;
using Turbo.Crypto;
using Turbo.Crypto.Configuration;
using Turbo.Primitives.Crypto;
using Turbo.Primitives.Networking.Enums;
using Turbo.Primitives.Networking.Protocol;
using Turbo.Tests.Support;
using Xunit;
using BigInteger = Org.BouncyCastle.Math.BigInteger;

namespace Turbo.Tests.Crypto;

/// <summary>
/// The key clients encrypt with, kept with the packet ids they speak: made once for the ids in use,
/// made anew by the shuffle that draws new ids, and changed for the exchange only when those ids are.
/// </summary>
public sealed class EncryptionKeyPairTests
{
    private readonly MemoryPacketManifestStore _store = new();
    private readonly TestOptionsMonitor<CryptoConfig> _config = new(
        new CryptoConfig { Enabled = true }
    );

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task With_encryption_off_a_client_gets_no_key_and_none_is_made()
    {
        _config.Set(new CryptoConfig());
        var protocol = await StartAsync();

        await protocol.ShuffleAsync(Ct);

        (await protocol.ReadForClientAsync(waiting: true, Ct)).Encryption.Should().BeNull();
        _store.KeyPairs.Should().BeEmpty();
    }

    [Fact]
    public async Task Turned_on_the_ids_in_use_get_one_pair_and_keep_it()
    {
        var protocol = await StartAsync();

        var asked = await Task.WhenAll(
            Enumerable
                .Range(0, 4)
                .Select(_ => Task.Run(() => protocol.ReadForClientAsync(waiting: true, Ct), Ct))
        );
        var key = asked[0].Encryption!;

        asked.Should().OnlyContain(x => x.Encryption == key);
        asked[0].Ids.Revision.Should().Be(protocol.Revision);
        key.Modulus.Should().MatchRegex("^[0-9a-f]{512}$");
        key.Exponent.Should().Be("10001");
        new RsaService(protocol).PublicKey.Should().Be(key);

        (await (await StartAsync()).ReadForClientAsync(waiting: true, Ct))
            .Encryption.Should()
            .Be(key);
    }

    [Fact]
    public async Task A_key_asked_for_before_the_stored_ids_were_read_leaves_those_ids_alone()
    {
        var first = await StartAsync();
        await first.ShuffleAsync(Ct);
        await first.ActivatePendingAsync(Ct);
        _store.KeyPairs.Clear();

        var manifest = await PacketHarness
            .NewProtocol(_store, crypto: _config)
            .ReadForClientAsync(waiting: true, Ct);

        manifest.Ids.Revision.Should().Be(first.Revision);
        _store.Slots[PacketManifestSlot.Current].Revision.Should().Be(first.Revision);
    }

    [Fact]
    public async Task One_shuffle_changes_the_ids_and_the_key_and_both_wait_for_the_switch()
    {
        var protocol = await StartAsync();
        var rsa = new RsaService(protocol);
        var diffie = new DiffieService(rsa);
        var before = await protocol.ReadForClientAsync(waiting: true, Ct);
        var prime = Verified(before.Encryption!, diffie.GetSignedPrime());

        await protocol.ShuffleAsync(Ct);
        var next = await protocol.ReadForClientAsync(waiting: true, Ct);

        next.Ids.Revision.Should().NotBe(before.Ids.Revision);
        next.Encryption.Should().NotBeNull().And.NotBe(before.Encryption);

        // Everyone online still has the old ids and the old key.
        protocol.Revision.Should().Be(before.Ids.Revision);
        rsa.PublicKey.Should().Be(before.Encryption);

        (await protocol.ActivatePendingAsync(Ct)).Should().BeTrue();

        protocol.Revision.Should().Be(next.Ids.Revision);
        rsa.PublicKey.Should().Be(next.Encryption);
        Verified(next.Encryption!, diffie.GetSignedPrime()).Should().Be(prime);
        (await StartAsync()).KeyPair.Should().Be(protocol.KeyPair);
    }

    [Fact]
    public async Task Discarding_a_shuffle_drops_its_key_and_keeps_the_one_in_use()
    {
        var protocol = await StartAsync();
        var before = await protocol.ReadForClientAsync(waiting: true, Ct);

        await protocol.ShuffleAsync(Ct);
        (await protocol.DiscardPendingAsync(Ct)).Should().BeTrue();

        (await protocol.ReadForClientAsync(waiting: true, Ct))
            .Encryption.Should()
            .Be(before.Encryption);
        _store.KeyPairs.Keys.Should().Equal(PacketManifestSlot.Current);
    }

    [Fact]
    public async Task Turned_on_while_shuffled_ids_wait_they_get_the_key_and_the_ones_in_use_do_not()
    {
        _config.Set(new CryptoConfig());
        var protocol = await StartAsync();
        await protocol.ShuffleAsync(Ct);
        _config.Set(new CryptoConfig { Enabled = true });

        var next = await protocol.ReadForClientAsync(waiting: true, Ct);

        next.Encryption.Should().NotBeNull();
        protocol.KeyPair.Should().BeNull();

        await protocol.ActivatePendingAsync(Ct);

        new RsaService(protocol).PublicKey.Should().Be(next.Encryption);
    }

    [Fact]
    public async Task A_kept_pair_that_is_none_is_said()
    {
        var protocol = await StartAsync();
        _store.KeyPairs[PacketManifestSlot.Current] = "bm90IGEga2V5";
        await protocol.ReloadAsync(Ct);

        new RsaService(protocol)
            .Invoking(x => x.PublicKey)
            .Should()
            .Throw<InvalidOperationException>()
            .WithMessage("*packet_manifests.key_pair*is not an RSA private key*");
    }

    private async Task<IPacketProtocol> StartAsync()
    {
        var protocol = PacketHarness.NewProtocol(_store, crypto: _config);

        await protocol.ReloadAsync(Ct);

        return protocol;
    }

    /// <summary>Reads a signed value as a client does, with nothing but the key it was given.</summary>
    private static BigInteger Verified(RsaPublicKey key, string signed)
    {
        var cipher = new Pkcs1Encoding(new RsaEngine());
        cipher.Init(
            false,
            new RsaKeyParameters(
                false,
                new BigInteger(key.Modulus, 16),
                new BigInteger(key.Exponent, 16)
            )
        );
        var bytes = Hex.Decode(signed);

        return new BigInteger(Encoding.UTF8.GetString(cipher.ProcessBlock(bytes, 0, bytes.Length)));
    }
}
