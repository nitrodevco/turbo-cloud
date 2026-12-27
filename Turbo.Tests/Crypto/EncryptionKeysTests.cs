using System.Text;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Org.BouncyCastle.Crypto.Encodings;
using Org.BouncyCastle.Crypto.Engines;
using Org.BouncyCastle.Crypto.Parameters;
using Org.BouncyCastle.Utilities.Encoders;
using Turbo.Crypto;
using Turbo.Crypto.Configuration;
using Turbo.Primitives.Crypto;
using Turbo.Primitives.Players;
using Turbo.Primitives.Settings;
using Turbo.Tests.Support;
using Xunit;
using BigInteger = Org.BouncyCastle.Math.BigInteger;

namespace Turbo.Tests.Crypto;

/// <summary>
/// The key clients are built with, over the server's real settings: nothing while encryption is
/// off, and with it on a pair the server makes once, keeps, and exchanges keys with at once.
/// </summary>
public sealed class EncryptionKeysTests : IDisposable
{
    private const string ENABLED = "Turbo:Crypto:Enabled";
    private const string KEY_PAIR = "Turbo:Crypto:KeyPair";

    private static readonly PlayerId STAFF = new(7);

    private readonly SqliteDb _db = new();
    private readonly SettingsHarness _settings;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public EncryptionKeysTests()
    {
        _settings = new SettingsHarness(_db, "{}", (services, configuration) =>
            services.Configure<CryptoConfig>(configuration.GetSection(CryptoConfig.SECTION_NAME))
        );
    }

    public void Dispose()
    {
        _settings.Dispose();
        _db.Dispose();
    }

    [Fact]
    public async Task With_encryption_off_a_client_gets_no_key_and_none_is_made()
    {
        (await Keys(_settings).GetClientKeyAsync(Ct)).Should().BeNull();

        _settings.Live<CryptoConfig>().KeyPair.Should().BeEmpty();
    }

    [Fact]
    public async Task Turned_on_the_server_makes_one_pair_and_keeps_it()
    {
        await _settings.Settings.SaveAsync(ENABLED, "true", STAFF, Ct);
        var keys = Keys(_settings);

        var made = await Task.WhenAll(
            Enumerable.Range(0, 4).Select(_ => Task.Run(() => keys.GetClientKeyAsync(Ct), Ct))
        );

        made.Should().OnlyContain(x => x != null && x == made[0]);
        made[0]!.Modulus.Should().MatchRegex("^[0-9a-f]{512}$");
        made[0]!.Exponent.Should().Be("10001");

        using var restarted = _settings.Restart();

        (await Keys(restarted).GetClientKeyAsync(Ct)).Should().Be(made[0]);

        // The private half is never shown, nor kept in the history.
        _settings.Settings.Get(KEY_PAIR)!.Secret.Should().BeTrue();
        (await _settings.Settings.HistoryAsync(0, Ct))
            .Items.Where(x => x.Path == KEY_PAIR)
            .Should()
            .ContainSingle()
            .Which.After.Should()
            .BeNull();
    }

    [Fact]
    public async Task The_running_server_exchanges_keys_with_the_pair_it_made_and_with_the_next_one()
    {
        var rsa = new RsaService(_settings.Monitor<CryptoConfig>());
        var diffie = new DiffieService(rsa);

        diffie.HasKey.Should().BeFalse();

        await _settings.Settings.SaveAsync(ENABLED, "true", STAFF, Ct);
        var first = (await Keys(_settings, rsa).GetClientKeyAsync(Ct))!;

        diffie.HasKey.Should().BeTrue();
        var prime = Verified(first, diffie.GetSignedPrime());

        // Put back, the setting is empty again and the next build is given a new pair.
        await _settings.Settings.ResetAsync(KEY_PAIR, STAFF, Ct);
        var second = (await Keys(_settings, rsa).GetClientKeyAsync(Ct))!;

        second.Should().NotBe(first);
        Verified(second, diffie.GetSignedPrime()).Should().Be(prime);
    }

    [Fact]
    public async Task A_server_that_could_not_read_the_panels_settings_does_not_replace_the_pair()
    {
        var fakes = new Fakes();
        fakes.Handlers["get_StartupLoadError"] = _ => "no database";
        var config = new TestOptionsMonitor<CryptoConfig>(new CryptoConfig { Enabled = true });
        var keys = new EncryptionKeys(
            new RsaService(config),
            config,
            fakes.Create<IServerSettings>(),
            NullLogger<IEncryptionKeys>.Instance
        );

        var ask = () => keys.GetClientKeyAsync(Ct);

        (await ask.Should().ThrowAsync<InvalidOperationException>()).WithMessage("*no database*");
        fakes.Log.Of("SaveAsync").Should().BeEmpty();
    }

    [Fact]
    public void A_setting_that_is_no_key_pair_is_named()
    {
        var rsa = new RsaService(
            new TestOptionsMonitor<CryptoConfig>(new CryptoConfig { KeyPair = "bm90IGEga2V5" })
        );

        rsa.Invoking(x => x.PublicKey)
            .Should()
            .Throw<InvalidOperationException>()
            .WithMessage($"{KEY_PAIR} is not an RSA private key*");
    }

    private static EncryptionKeys Keys(SettingsHarness settings, RsaService? rsa = null) =>
        new(
            rsa ?? new RsaService(settings.Monitor<CryptoConfig>()),
            settings.Monitor<CryptoConfig>(),
            settings.Settings,
            NullLogger<IEncryptionKeys>.Instance
        );

    /// <summary>Reads a signed value as a client does, with nothing but the key it was built with.</summary>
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
